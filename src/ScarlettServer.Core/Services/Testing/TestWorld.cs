using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using ScarlettServer.Services.State;
using ScarlettServer.Services.Storage;

namespace ScarlettServer.Services.Testing;

/// <summary>
/// A server with nothing but its scripts: no network, no game and no players but the ones of the tests. What a script keeps goes to a folder
/// that is thrown away. Everything here runs in the thread of the scripts, except what says otherwise.
/// </summary>
internal sealed class TestWorld : IDisposable
{
    /// <summary>The resource that runs the tests.</summary>
    public const string KitName = "resource-test";
    private const int StartingMoney = 5000;
    private long _lastVisit;
    private readonly Dictionary<long, WebAnswer?> _visits = [];

    private sealed class Guest
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public string Role { get; init; } = "";
        public DoorVerdict? Verdict { get; set; }
        public RelayPlayer? At { get; set; }
        public long Cash { get; set; } = StartingMoney;
        public CharacterAppearance Looks { get; set; } = new();
        public long Bank { get; set; }
        public bool ChatMuted { get; set; }
        public bool VoiceMuted { get; set; }
        public int Radio { get; set; }
        public int Call { get; set; }
        public bool Hidden { get; set; }
        public List<ScriptMessage> Heard { get; } = [];
    }

    private readonly Dictionary<string, Guest> _guests = new(StringComparer.OrdinalIgnoreCase);
    private readonly EntityRegistry _entities = new();
    private readonly StructuredStorageService _storage;
    private readonly Database.DatabaseService _database;
    private readonly Func<string, (ParsedResourceManifest Manifest, string Directory)?> _find;
    private readonly List<(string Level, string Source, string Text)> _said = [];
    private readonly TaskCompletionSource _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WorldWish _sky = new(12, 0, "clear", 1, 1, true);
    private bool _cycling;
    private long _beganAt = Environment.TickCount64;

    public TestWorld(string folder, IReadOnlyCollection<string> resources, Func<string, (ParsedResourceManifest Manifest, string Directory)?> find)
    {
        _find = find;
        _storage = new StructuredStorageService(Path.Combine(folder, "data"));
        _database = new Database.DatabaseService(Path.Combine(folder, "data", "resources.db"), _ => null, (level, text) => Say(level, "database", text));
        _ = _entities.SetMode(EntityAuthorityMode.All);
        var ace = new AcePermissionService(Path.Combine(folder, "data", "ace.json"));
        ace.AddAce($"resource.{KitName}", "command", allow: true, persist: false);
        World = new ScriptWorld(new ScriptWorldServices
        {
            Log = Say, Ace = ace, Kvp = new KvpStoreService(_storage), Database = _database,
            Entities = new Things(_entities), Send = Hear, Tester = Call,
            FindPlayer = id => Of(id)?.At, RoleOf = id => Of(id)?.Role ?? "",
            FindResource = find, ResourceNames = () => [.. resources], ControlResource = Control,
            SetBucket = (id, bucket) => { if (Of(id) is { At: { } at } g) Move(g, at with { Bucket = bucket }); },
            Hide = (id, on) => { if (Of(id) is { } g) g.Hidden = on; }, IsHidden = id => Of(id)?.Hidden ?? false,
            Drop = (id, _) => Leave(id),
            TempBan = (id, _) => Leave(id),
            Web = () => false, WebIn = () => true,  // a test must not buy, publish or ban anything outside
            MayOrder = id => id == KitName || Resources.BaseResources.Names.Contains(id, StringComparer.OrdinalIgnoreCase),
            RunConsole = line => { Say("INFO", "console", "/" + line); return true; },
            MuteChat = (id, on) => { if (Of(id) is { } g) g.ChatMuted = on; }, ChatMuted = id => Of(id)?.ChatMuted ?? false,
            MuteVoice = (id, on) => { if (Of(id) is { } g) g.VoiceMuted = on; }, IsVoiceMuted = id => Of(id)?.VoiceMuted ?? false,
            SetRadio = (id, talks, _) => { if (Of(id) is { } g) g.Radio = talks; }, RadioOf = id => Of(id)?.Radio ?? 0,
            SetCall = (id, call) => { if (Of(id) is { } g) g.Call = call; }, CallOf = id => Of(id)?.Call ?? 0,
            Clock = () => (_sky.Hour!.Value, _sky.Minute!.Value, 0), SetClock = (hour, minute, _) => _sky = _sky with { Hour = hour, Minute = minute },
            Weather = () => (_sky.Weather!, _cycling),
            LendWeather = (name, _) => { _cycling = name == "cycle"; if (name is null) _sky = _sky with { Weather = "clear" }; else if (!_cycling) _sky = _sky with { Weather = name }; },
            World = () => _sky,
            ChangeWorld = w =>
            {
                _sky = new WorldWish(w.Hour ?? _sky.Hour, w.Minute ?? _sky.Minute, w.Weather ?? _sky.Weather, w.Traffic ?? _sky.Traffic, w.Peds ?? _sky.Peds, w.Cops ?? _sky.Cops);
                return true;
            },
            CharacterOf = id => Of(id)?.Looks, Creator = () => (true, default, default),
            SaveCharacter = (id, made, _) =>
            {
                if (Of(id) is not { } g) return false;
                made.Completed = true;
                g.Looks = made;
                return true;
            },
            MoneyOf = id => Of(id) is { } g ? (g.Cash, g.Bank) : null,
            MoveMoney = (id, amount, _, _) => Pay(id, amount, 0),
            BankMoney = (id, amount, _, _) => Pay(id, -amount, amount),
            GiveBank = (id, amount, _, _) => Pay(id, 0, amount),
            SendMoney = (from, to, amount, _, _) => amount > 0 && Of(to) is not null && Pay(from, 0, -amount) && Pay(to, 0, amount),
        });
        _entities.Removed = World.EntityRemoved;
        World.Post(() =>
        {
            foreach ((string name, string value) in new[]
            {
                ("sv_maxclients", "32"), ("sv_hostname", "Test"), ("sv_projectName", "Test"), ("onesync", "on"), ("gamename", "gta6"), ("scarlett_language", I18n.CurrentCode),
                ("esx:locale", I18n.CurrentCode), ("qb_locale", ServerApiHost.QbLanguage), ("scarlett_version", ServerApiHost.CurrentServerVersion),
            })
                World.SetConvar(name, value, true);
        });
    }

    public ScriptWorld World { get; }
    /// <summary>The last test has ended. From any thread.</summary>
    public Task Finished => _finished.Task;
    /// <summary>The one that is running, and since when. From any thread.</summary>
    public (string Name, long Ms) Now { get { lock (_said) return (Running, Environment.TickCount64 - _beganAt); } }
    private string Running { get; set; } = "";
    public List<ResourceTestCase> Cases { get; } = [];
    public IReadOnlyList<(string Level, string Source, string Text)> Said { get { lock (_said) return [.. _said]; } }

    private void Say(string level, string source, string text) { lock (_said) _said.Add((level, source, text)); }
    private Guest? Of(string id) => _guests.GetValueOrDefault(id);
    private Guest? Numbered(long number) => _guests.Values.FirstOrDefault(g => g.At is not null && World.NumberOf(g.Id) == number);
    private Guest ByNumber(long number) => Numbered(number) ?? throw new ScriptCallException("that player has left");

    private bool Hear(string id, byte[] message)
    {
        if (Of(id) is not { } g || !Snet2ScriptWire.TryDecode(message, out ScriptMessage m)) return false;
        if (m.Kind == ScriptMessageKind.Event) g.Heard.Add(m);
        return true;
    }

    private bool Pay(string id, long cash, long bank)
    {
        if (Of(id) is not { } g || g.Cash + cash < 0 || g.Bank + bank < 0) return false;
        (g.Cash, g.Bank) = (g.Cash + cash, g.Bank + bank);
        return true;
    }

    private bool Control(string id, bool run)
    {
        if (_find(id) is not { } r) return false;
        World.Post(() => { if (run) World.Start(r.Manifest, r.Directory); else World.Stop(id); });
        return true;
    }

    private void Move(Guest g, RelayPlayer at)
    {
        g.At = at;
        _ = _entities.UpdatePeer(new EntityPeerUpdate(g.Id, at.Bucket, at.X, at.Y, at.Z, at.Seat, at.VehicleNetId, Capable: true), Environment.TickCount64);
    }

    private void Leave(string id)
    {
        if (!_guests.Remove(id, out Guest? g)) return;
        _ = _entities.RemovePeer(id, Environment.TickCount64);
        World.PlayerGone(id, g.At);
    }

    private async Task WaitAtDoor(Guest g, Door door)
    {
        DoorVerdict said = await door.Verdict.ConfigureAwait(false);
        World.Post(() => g.Verdict = said);
    }

    private async Task VisitAsync(long number, string resource, WebQuestion question)
    {
        WebAnswer? page = await World.AskResourceAsync(resource, question).ConfigureAwait(false);
        World.Post(() => _visits[number] = page);
    }

    /// <summary>What kit.lua asks for.</summary>
    private byte[] Call(ref MpReader a)
    {
        string what = a.ReadString();
        switch (what)
        {
            case "begins":
                lock (_said) (Running, _beganAt) = (a.ReadString(), Environment.TickCount64);
                break;
            case "ended": Cases.Add(new ResourceTestCase(a.ReadString(), a.ReadTruth(), a.ReadString())); break;
            case "finished": _finished.TrySetResult(); break;
            case "skip": World.Skip(TimeSpan.FromMilliseconds(Math.Clamp(a.ReadNumber(), 0, 366.0 * 86_400_000))); break;
            case "knock":
            {
                string id = $"test-{_guests.Count + Cases.Count * 100 + 1}", name = a.ReadString();
                _guests[id] = new Guest { Id = id, Name = name, Role = a.ReadString() };
                _ = WaitAtDoor(_guests[id], World.Knock(id, name, "127.0.0.1"));
                return MpWriter.One(id);
            }
            case "enter":
            {
                Guest g = Of(a.ReadString())!;
                if (g.Verdict is not { } verdict) return MpWriter.One(false);
                if (!verdict.Allowed) { _guests.Remove(g.Id); return new MpWriter().Array(2).Int(0).Text(verdict.Reason).ToArray(); }
                Move(g, new RelayPlayer(g.Id, g.Name, 0, 0, 0, 0, 30, "127.0.0.1", 0, -1, Health: 200));
                ushort number = World.PlayerSeen(g.Id, g.Name);
                World.ChannelOpened(g.Id);
                return MpWriter.One((long)number);
            }
            case "leaves": if (Numbered(a.ReadInt()) is { } gone) Leave(gone.Id); break;  // a script may have put them out
            case "says": World.MessageArrived(ByNumber(a.ReadInt()).Id, new ScriptMessage(ScriptMessageKind.ClientCommand, Text: a.ReadString())); break;
            case "emits":
            {
                string id = ByNumber(a.ReadInt()).Id, name = a.ReadString();
                var rest = new List<byte[]>();
                while (!a.End) rest.Add(a.ReadRaw().ToArray());
                var w = new MpWriter().Array(rest.Count);
                foreach (byte[] one in rest) w.Raw(one);
                World.MessageArrived(id, new ScriptMessage(ScriptMessageKind.ClientEvent, name) { Data = w.ToArray() });
                break;
            }
            case "heard":
            {
                List<ScriptMessage> heard = ByNumber(a.ReadInt()).Heard;
                string name = a.ReadString();
                int at = heard.FindIndex(m => m.Name == name);
                if (at < 0) return MpWriter.One(false);
                var came = new MpReader(heard[at].Data);
                heard.RemoveAt(at);
                int count = came.ReadArrayHeader();
                var w = new MpWriter().Array(count + 1).Bool(true);
                for (int i = 0; i < count; i++) w.Raw(came.ReadRaw());
                return w.ToArray();
            }
            case "visit":
            {
                long number = ++_lastVisit;
                _ = VisitAsync(number, a.ReadString(), new WebQuestion("127.0.0.1", a.ReadString(), a.ReadString(), [], a.ReadBytes().ToArray()));
                return MpWriter.One(number);
            }
            case "visited":
                if (!_visits.Remove(a.ReadInt(), out WebAnswer? page)) return MpWriter.One(false);
                return new MpWriter().Array(2).Int(page?.Status ?? 404).TextBytes(page?.Body ?? []).ToArray();
            case "goes":
            {
                Guest g = ByNumber(a.ReadInt());
                Move(g, g.At! with { X = a.ReadNumber(), Y = a.ReadNumber(), Z = a.ReadNumber(), Heading = a.ReadNumber() * Math.PI / 180 });
                break;
            }
            case "sits":
            {
                Guest g = ByNumber(a.ReadInt());
                uint car = (uint)a.ReadInt();
                int seat = (int)a.ReadInt() + 1;
                if (car == 0) Move(g, g.At! with { VehicleNetId = 0, Seat = -1 });
                else if (_entities.TryGet(car, out EntityView e)) Move(g, g.At! with { VehicleNetId = car, Seat = seat, X = e.X, Y = e.Y, Z = e.Z });
                else throw new ScriptCallException("there is no such vehicle");
                break;
            }
        }
        return MpWriter.Nothing;
    }

    public void Dispose()
    {
        World.Dispose();
        _database.Dispose();
        _storage.Dispose();
    }

    private sealed class Things(EntityRegistry all) : IScriptEntities
    {
        private static long Ms => Environment.TickCount64;
        public uint Create(string resource, Snet2EntityKind kind, ulong model, double x, double y, double z, double headingDegrees, int bucket, bool parked) =>
            all.CreateScripted(resource, kind, model, x, y, z, headingDegrees * Math.PI / 180, bucket, Ms, parked).NetId;
        public bool Delete(uint netId) { bool there = all.TryGet(netId, out _); if (there) _ = all.Remove(netId); return there; }
        public bool LetGo(uint netId) => all.LetGo(netId);
        public void SetFuel(uint netId, double level) { }
        public byte[] LookOf(uint netId) => all.LookOf(netId);
        public bool SetLook(uint netId, byte[] look) => all.SetLook(netId, look);
        public void DeleteAllOf(string resource) => all.RemoveAllOf(resource);
        public EntityView? Find(uint netId) => all.TryGet(netId, out EntityView e) ? e : null;
        public IReadOnlyList<EntityView> All() => all.GetAll();
        public void SetBucket(uint netId, int bucket) => all.SetBucket(netId, bucket);
        public void SetEmpty(int bucket, bool traffic, bool people) => all.SetEmpty(bucket, traffic, people);
        public void SetEmptyAreas(IEnumerable<StreetArea> areas) => all.SetEmptyAreas(areas);
        public void SetEntitySight(uint netId, double metres) => all.SetEntitySight(netId, metres);
        public void SetPlayerSight(string playerId, double metres) => all.SetPlayerSight(playerId, metres);
        public void SetOrphanMode(uint netId, EntityOrphanMode mode) => all.SetOrphanMode(netId, mode);
        public void ShareAlone(bool on) => all.ShareAlone = on;
        public EntityOrphanMode OrphanModeOf(uint netId) => all.OrphanModeOf(netId);
        public void SetCompany(uint netId, string? playerId) => all.SetCompany(netId, playerId);
    }
}
