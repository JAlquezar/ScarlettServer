using System.Net;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>
/// Which engine runs the resources. With ClientScripts off it is the one of always, only in the server. With it on, the new one
/// runs them here and in the game of each player. The change happens with players inside: everything stops in one and starts in the other.
/// </summary>
public sealed partial class ServerApiHost
{
    private readonly object _engineGate = new();
    private bool _resourcesOpen;
    private volatile ScriptWorld? _world;

    /// <summary>The new engine while it is on.</summary>
    public ScriptWorld? ScriptWorld => _world;
    public IReadOnlyList<string> NameWords => _config.BlockedNameWords;

    public IReadOnlyList<string> WebPlaces => WebPlace.Words(_config.WebAllow);

    /// <summary>What the scripts would answer about that player, that group or that resource, and because of which rule.</summary>
    public string ExplainPermission(string name, string? playerId, string ace)
    {
        AceDecision d = Ace.Explain(playerId is null ? [name]
            : ScriptWorld.PrincipalsOf(_world?.NumberOf(playerId) ?? 0, playerId, InGame(playerId)?.Address, Access.GetRole(playerId)), ace);
        string answer = $"{name} {(d.Allowed ? "may" : "may NOT")} {ace}";
        if (d.Rule is { } rule)
            return $"{answer}: add_ace {rule.Principal} {rule.AceObject} {(rule.Allow ? "allow" : "deny")}{(d.Through.Count > 1 ? $"  (through {string.Join(" > ", d.Through)})" : "")}";
        string give = playerId is null ? name : $"identifier.license:{playerId}";
        return $"{answer}: no rule speaks of it. To allow it: add_ace {give} {ace} allow{(ace.Contains('.') ? "" : $". For the order /{ace}, ask about command.{ace}")}";
    }

    private void ApplyScripts()
    {
        lock (_engineGate)
        {
            bool wanted = _resourcesOpen && _config.ClientScripts;
            if (wanted && _world is null)
            {
                if (!ResourceVm.Available(out string why))
                {
                    EmitLog("ERROR", "scripts", $"Client scripts cannot be turned on: {why}");
                    return;
                }
                Scripts.StopLoop();
                foreach (ResourceInfo r in Resources.GetAll()) Scripts.StopResource(r.Id);
                ScriptWorld world = OpenWorld();
                List<(ParsedResourceManifest, string)> starting = ResourcesInOrder().ToList();
                Prepare(starting);
                foreach ((ParsedResourceManifest manifest, string directory) in starting) world.Post(() => world.Start(manifest, directory));
                _world = world;
                EmitLog("INFO", "scripts", "Client scripts on: resources run in the new engine, and the players download theirs.");
            }
            else if (!wanted && _world is { } old)
            {
                _world = null;
                UdpRelay?.SetScripts(null);
                if (UdpRelay is not null) (UdpRelay.Entities.Removed, UdpRelay.UsualRadio) = (null, () => 1);
                old.Dispose();
                if (_resourcesOpen) StartOldEngine();
                EmitLog("INFO", "scripts", "Client scripts off: resources run only in the server, in the previous engine.");
            }
            string pages = NuiOption.Normalize(_config.Nui);
            _world?.Post(() => _world?.SetConvar(NuiOption.Convar, pages, replicated: true));
            if (_world is { } now && UdpRelay is { } relay)
            {
                relay.Entities.Removed = now.EntityRemoved;
                relay.UsualRadio = now.UsualRadio;
                relay.SetScripts(now);
            }
        }
    }

    private void StartOldEngine()
    {
        if (!Scripts.IsRuntimeAvailable) return;
        Scripts.LoadAllActiveResources(Resources.DirectoryPath, id => Resources.IsRunning(id));
        Scripts.StartLoop();
    }

    private IEnumerable<(ParsedResourceManifest, string)> ResourcesInOrder()
    {
        List<ParsedResourceManifest> active = Resources.GetParsedManifests().Where(m => Resources.IsRunning(m.Id)).ToList();
        foreach (ParsedResourceManifest m in InOrder(active))
            if (Resources.Find(m.Id) is { } found) yield return found;
    }

    private void TellWorld() => UdpRelay?.BroadcastRaw($"WORLD:{WorldSync.SerializeCompactState()}");

    private ScriptWorld OpenWorld()
    {
        var world = new ScriptWorld(new ScriptWorldServices
        {
            // The console does not show the category, and with many resources it matters who speaks.
            Log = (level, source, text) => EmitLog(level, source, $"[{source}] {text}"),
            Ace = Ace, Kvp = Kvp, Limiter = EventLimiter, Database = Database,
            Send = (id, message) => UdpRelay?.SendScript(id, message) ?? false,
            FindPlayer = InGame,
            Clock = () => WorldSync.ClockAt(),
            SetClock = (hour, minute, scale) => { WorldSync.SetClock(hour, minute, scale); TellWorld(); },
            Weather = () => WorldSync.WeatherNow,
            LendWeather = (setting, ms) => { WorldSync.LendWeather(setting, ms); TellWorld(); },
            ChangeWorld = ChangeWorld, World = WorldNow,
            RoleOf = Access.GetRole,
            Drop = (id, reason) => KickPlayer(id, reason),
            SetBucket = (id, bucket) => UdpRelay?.SetPlayerRoutingBucket(id, bucket),
            // Outside the thread of the scripts: starting a resource waits for the engine lock.
            ControlResource = (id, run) => { if (Resources.Find(id) is null) return false; _ = Task.Run(() => SetResourceRunning(id, run)); return true; },
            FindResource = Resources.Find,
            ResourceNames = () => Resources.GetAll().Select(r => r.Id).ToList(),
            Entities = new RelayScriptEntities(() => UdpRelay),
            TasksOn = () => UdpRelay is { } r && r.FullSync && !r.FullSyncOff.HasFlag(LiveParts.Tasks),
            LoadScreenFacts = LoadScreenFacts,
            WhyGone = id => _whyGone.TryRemove(id, out string? reason) ? reason : "disconnected",
            RunConsole = line => ConsoleCommandProcessor.TryOrderPlayer(line, this) ?? RunLater(line),
            IsBase = Resources.IsBase,
            MayOrder = name => Resources.IsBase(name) || IsCopy(name),
            AllHud = () => ScarlettServer.Services.Resources.BaseResources.IsOff(_config.BaseResources),
            SayInChat = (id, name, text, echo) => UdpRelay?.SayInChat(id, name, text, echo),
            MuteChat = (id, muted) => UdpRelay?.SetChatMuted(id, muted),
            ChatMuted = id => UdpRelay?.IsChatMuted(id) ?? false,
            Pvp = Pvp,
            MuteVoice = (id, on) => { if (on) UdpRelay?.MuteVoice(id); else UdpRelay?.UnmuteVoice(id); },
            IsVoiceMuted = id => UdpRelay?.IsVoiceMuted(id) ?? false,
            SetRadio = (id, talks, hears) => UdpRelay?.SetRadio(id, talks, hears),
            RadioOf = id => UdpRelay?.RadioOf(id).Talks ?? 0,
            SetCall = (id, call) => UdpRelay?.SetCall(id, call),
            CallOf = id => UdpRelay?.CallOf(id) ?? 0,
            TempBan = (id, reason) => BanPlayer(id, UdpRelay?.FindPlayer(id)?.Name, null, reason, TimeSpan.FromMinutes(10), includeIp: false, actor: "script"),
            MoneyOf = id => Players.GetById(id) is { } rec ? (rec.Stats.Money, rec.Stats.Bank) : null,
            MoveMoney = (id, amount, resource, why) =>
            {
                if (!Players.TryMoveMoney(id, amount)) return false;
                Logs.WriteAudit(resource, amount < 0 ? "money_take" : "money_give", id, $"{Math.Abs(amount)} {why}");
                return true;
            },
            SendMoney = (from, to, amount, resource, why) =>
            {
                if (!Players.TrySendMoney(from, to, amount)) return false;
                Logs.WriteAudit(resource, "money_send", from, $"{amount} to {to} {why}");
                return true;
            },
            BankMoney = (id, amount, resource, why) =>
            {
                if (!Players.TryBankMoney(id, amount)) return false;
                Logs.WriteAudit(resource, amount < 0 ? "bank_withdraw" : "bank_deposit", id, $"{Math.Abs(amount)} {why}");
                return true;
            },
            GiveBank = (id, amount, resource, why) =>
            {
                if (!Players.TryGiveBank(id, amount)) return false;
                Logs.WriteAudit(resource, "bank_give", id, $"{amount} {why}");
                return true;
            },
            CharacterOf = id => Players.GetById(id) is { } rec ? rec.Appearance ?? new CharacterAppearance() : null,
            SaveCharacter = (id, made, resource) => KeepCharacter(id, made, true, resource) is not null,
            Creator = CreatorSettings,
            AllowJumps = (id, ms) => UdpRelay?.AllowJumps(id, ms),
            Hide = (id, hidden) => UdpRelay?.Hide(id, hidden),
            IsHidden = id => UdpRelay?.IsHidden(id) == true,
            Watch = (id, other) => UdpRelay?.Watch(id, other),
            OwnWrite = Watcher.Expect,
            Web = () => _config.ResourceWeb, WebAllow = () => _config.WebAllow, WebPort = () => _config.InfoPort,
            JavaScript = () => _config.JavaScript,
            DialectSetting = name => ResourceDialect.SettingFrom(_config.Dialects, name),
        });
        foreach ((string name, string value, bool replicated) in StandardConvars()) world.Post(() => world.SetConvar(name, value, replicated));
        foreach ((string name, (string value, bool replicated)) in _serverConvars) world.Post(() => world.SetConvar(name, value, replicated));
        return world;
    }

    private static readonly System.Text.Json.JsonSerializerOptions PlainLetters = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>set scarlett_autostart off: the game waits in its title for the player, as when they play alone.</summary>
    public const string AutoStart = "scarlett_autostart";

    /// <summary>"server" arrives to the page as a message, and "handover" is what it finds in window.nuiHandoverData. "start" is for the plugin: whether it passes the title by itself.</summary>
    private string? LoadScreenFacts(string player) => NuiOption.Normalize(_config.Nui) == NuiOption.Off ? null : System.Text.Json.JsonSerializer.Serialize(new
    {
        server = new { hostname = _config.ServerName, desc = _config.Description, tags = _config.Tags, players = UdpRelay?.ActivePeers ?? 0, max = _config.MaxPlayers },
        handover = new { name = player },
        start = !(_serverConvars.TryGetValue(AutoStart, out var set) && set.Value.Equals("off", StringComparison.OrdinalIgnoreCase)),
    }, PlainLetters);

    /// <summary>Starts or stops a resource in the engine that is running. False when there is no such resource.</summary>
    /// <param name="prepared">Its tables and its permissions were already looked at, with the ones of others.</param>
    public bool SetResourceRunning(string id, bool running, bool prepared = false)
    {
        lock (_engineGate)
        {
            if (!Resources.SetRunning(id, running)) return false;
            if (!_resourcesOpen) return true;
            if (running && Resources.Find(id) is { } found) StartResource(found.Manifest, found.Directory, prepared);
            else if (_world is { } world) world.Post(() => world.Stop(id));
            else Scripts.StopResource(id);
            return true;
        }
    }

    /// <summary>An order of the console, from a script. Outside its thread: many of them start and stop resources.</summary>
    private bool RunLater(string line)
    {
        _ = Task.Run(() => ConsoleCommandProcessor.TryExecute("/" + line, this, _config, ConfigFilePath));
        return true;
    }

    /// <summary>The units of a resource are decided when it starts, so the ones that change have to start again.</summary>
    public void RestartForDialect(string id)
    {
        if (_world is not { } world) return;
        world.Post(() =>
        {
            foreach (string changed in world.WithAnotherDialect())
                if (id == "*" || changed.Equals(id, StringComparison.OrdinalIgnoreCase)) _ = Task.Run(() => SetResourceRunning(changed, true));
        });
    }

    /// <summary>After /js: the resources that have some start again, with it or without it.</summary>
    public void RestartForJavaScript()
    {
        if (_world is not { } world) return;
        world.Post(() => { foreach (string id in world.WithJavaScript()) _ = Task.Run(() => SetResourceRunning(id, true)); });
    }

    public IReadOnlyList<string> FormatDialects() => _world?.Dialects ?? [];

    private void StartResource(ParsedResourceManifest manifest, string directory, bool prepared = false)
    {
        if (!prepared) Prepare([(manifest, directory)]);
        if (_world is { } world) world.Post(() => world.Start(manifest, directory));
        else if (Scripts.IsRuntimeAvailable) Scripts.StartResource(manifest, directory);
    }

    /// <summary>A line of the console that is not a command of the server.</summary>
    public bool TryRunScriptCommand(string line)
    {
        string name = line.TrimStart('/').Split(' ', 2)[0];
        if (_world is not { } world) return false;
        if (!world.HasCommand(name) && ScriptWorld.IsRule(name)) return world.RunRule(line);
        if (!world.HasCommand(name)) return false;
        world.Post(() => world.RunCommand(line, 0));
        return true;
    }

    public string FormatScripts() => _world is null ? "" : $"resources={_world.RunningCount} players={_world.ListeningCount}";

    private async Task SendBlobAsync(HttpListenerContext ctx, string sha)
    {
        await using Stream? data = sha.Length == 64 && sha.All(char.IsAsciiHexDigitLower) ? _world?.Packages.Open(sha, _digests) : null;
        if (data is null)
        {
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Nothing with that digest." });
            return;
        }
        ctx.Response.Headers["Cache-Control"] = "public, max-age=31536000, immutable";
        await SendContentAsync(ctx, data, sha);
    }

    /// <summary>The registry of the relay, for the scripts.</summary>
    private sealed class RelayScriptEntities(Func<ScarlettUdpRelay?> relay) : IScriptEntities
    {
        public uint Create(string resource, Snet2EntityKind kind, ulong model, double x, double y, double z, double headingDegrees, int bucket, bool parked) =>
            relay()?.CreateScriptEntity(resource, kind, model, x, y, z, headingDegrees * Math.PI / 180, bucket, parked) ?? 0;
        public bool LetGo(uint netId) => relay()?.Entities.LetGo(netId) ?? false;
        public void SetFuel(uint netId, double level)
        {
            if (double.IsFinite(level)) relay()?.AmendVehicle(netId, a => a with { Fuel = (byte)Math.Round(Math.Clamp(level, 0, 100) * 2.54) });
        }
        public bool Delete(uint netId) => relay()?.DeleteScriptEntity(netId) ?? false;
        public byte[] LookOf(uint netId) => relay()?.Entities.LookOf(netId) ?? [];
        public bool SetLook(uint netId, byte[] look) => relay()?.SetVehicleLook(netId, look) ?? false;
        public void DeleteAllOf(string resource) => relay()?.DeleteScriptEntities(resource);
        public EntityView? Find(uint netId) => relay() is { } r && r.Entities.TryGet(netId, out EntityView e) ? e : null;
        public IReadOnlyList<EntityView> All() => relay()?.Entities.GetAll() ?? [];
        public void SetBucket(uint netId, int bucket) => relay()?.Entities.SetBucket(netId, bucket);
        public void SetEmpty(int bucket, bool traffic, bool people) => relay()?.Entities.SetEmpty(bucket, traffic, people);
        public void SetEmptyAreas(IEnumerable<StreetArea> areas) => relay()?.Entities.SetEmptyAreas(areas);
        public void SetEntitySight(uint netId, double metres) => relay()?.Entities.SetEntitySight(netId, metres);
        public void SetOrphanMode(uint netId, EntityOrphanMode mode) => relay()?.Entities.SetOrphanMode(netId, mode);
        public void ShareAlone(bool on) { if (relay() is { } r) r.Entities.ShareAlone = on; }
        public EntityOrphanMode OrphanModeOf(uint netId) => relay()?.Entities.OrphanModeOf(netId) ?? EntityOrphanMode.Usual;
        public LiveVehicleAct? StateOf(uint netId) => relay()?.VehicleStateOf(netId);
        public void SetCompany(uint netId, string? playerId) => relay()?.Entities.SetCompany(netId, playerId);
        public void SetPlayerSight(string playerId, double metres) => relay()?.Entities.SetPlayerSight(playerId, metres);
    }
}
