using System.Globalization;
using System.IO;
using System.Text;

namespace ScarlettServer.Services.Scripting;

/// <summary>The functions that a server script calls by name. Names and results follow FiveM, so that its resources find what they expect.</summary>
public sealed partial class ScriptWorld
{
    private const int MaxKvpBytes = 16 << 20;
    private readonly Dictionary<string, (string Value, bool Replicated)> _convars = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<long, Queue<string>> _finds = [];
    private long _lastFind;

    /// <summary>Every name that the scripts of the server may call, besides what the engine itself has.</summary>
    public IReadOnlyCollection<string> FunctionNames => _functionIds.Keys;

    private void Define(string name, Function f) => _functionIds[name] = AddFunction(f);
    private int AddFunction(Function f) { _functions.Add(f); return _functions.Count - 1; }

    private void DefineAll()
    {
        DefinePlayers();
        DefineDoor();
        DefineTools();
        DefineSockets();
        DefineDatabase();
        DefineHud();
        DefineMoney();
        DefineResources();
        DefineStorage();
        DefineEntities();
        DefineFiveM();
        DefineWeb();
        DefineConsole();
        DefineExtras();
        if (_s.Tester is { } tester) Define("ScarlettTest", (ResourceVm _, ref MpReader a) => tester(ref a));
        Define("CancelEvent", (ResourceVm _, ref MpReader _) =>
        {
            if (_cancelled.Count > 0) { _cancelled.Pop(); _cancelled.Push(true); }
            return Nothing;
        });
        Define("WasEventCanceled", (ResourceVm _, ref MpReader _) => MpWriter.One(_lastCancelled));
        Define("GetInvokingResource", (ResourceVm _, ref MpReader _) => MpWriter.One(_invoking.Count > 0 ? _invoking.Peek() : null));
        Define("ExecuteCommand", (ResourceVm vm, ref MpReader a) =>
        {
            string line = a.ReadString();
            string name = line.TrimStart('/').Split(' ', 2)[0];
            if ((!_commands.TryGetValue(name, out Command? c) || c.Restricted) && !MayOrder(vm, name, "ExecuteCommand")) return MpWriter.One(false);
            return MpWriter.One(RunCommand(line, 0) || RunRule(line) || RunFiveMOrder(line));
        });
        Define("IsAceAllowed", (ResourceVm vm, ref MpReader a) => MpWriter.One(_s.Ace.IsAllowed($"resource.{vm.Name}", a.ReadString())));
        Define("IsPrincipalAceAllowed", (ResourceVm _, ref MpReader a) => MpWriter.One(_s.Ace.IsAllowed(a.ReadString(), a.ReadString())));
    }

    // ---------------------------------------------------------------- players

    /// <summary>Scripts pass a player as a number or as its text.</summary>
    private Member? PlayerAt(ref MpReader a)
    {
        ReadOnlySpan<byte> raw = a.ReadRaw();
        if (raw is [0xC0]) return null;
        var one = new MpReader(raw);
        long n;
        if ((raw[0] & 0xE0) == 0xA0 || raw[0] == 0xD9) { if (!long.TryParse(one.ReadString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return null; }
        else n = one.ReadInt();
        return Numbered(n);
    }

    private IEnumerable<string> IdentifiersOf(Member m) => IdentifiersOf(m.Id, _s.FindPlayer(m.Id)?.Address ?? m.Ip);

    private static IEnumerable<string> IdentifiersOf(string id, string? address)
    {
        yield return "license:" + id;
        yield return "license2:" + id;
        yield return "scarlett:" + id;
        if (!string.IsNullOrEmpty(address)) yield return "ip:" + address;
    }

    private void DefinePlayers()
    {
        Define("GetPlayers", (ResourceVm _, ref MpReader _) =>
        {
            List<int> all = _members.Values.Where(m => m.Joined).Select(m => m.Number).Order().ToList();
            var list = new MpWriter().Array(1).Array(all.Count);
            foreach (int n in all) list.Text(n.ToString(CultureInfo.InvariantCulture));  // texts, as in FiveM
            return list.ToArray();
        });
        Define("GetNumPlayerIndices", (ResourceVm _, ref MpReader _) => MpWriter.One((long)_members.Values.Count(m => m.Joined)));
        Define("GetPlayerFromIndex", (ResourceVm _, ref MpReader a) =>
            MpWriter.One(_members.Values.Where(m => m.Joined).OrderBy(m => m.Number).ElementAtOrDefault((int)a.ReadInt())?.Number.ToString(CultureInfo.InvariantCulture)));
        Define("DoesPlayerExist", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is not null));
        Define("GetPlayerName", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a)?.Name));
        Define("GetPlayerPing", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? _s.FindPlayer(m.Id)?.PingMs ?? 0 : 0)));
        Define("GetPlayerEndpoint", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m ? SeenOf(m)?.Address : null));
        Define("GetPlayerIdentifiers", (ResourceVm _, ref MpReader a) =>
        {
            List<string> ids = PlayerAt(ref a) is { } m ? IdentifiersOf(m).ToList() : [];
            var list = new MpWriter().Array(1).Array(ids.Count);
            foreach (string id in ids) list.Text(id);
            return list.ToArray();
        });
        Define("GetNumPlayerIdentifiers", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? IdentifiersOf(m).Count() : 0)));
        Define("GetPlayerIdentifier", (ResourceVm _, ref MpReader a) =>
            MpWriter.One(PlayerAt(ref a) is { } m ? IdentifiersOf(m).ElementAtOrDefault((int)a.ReadInt()) : null));
        Define("GetPlayerIdentifierByType", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            string type = a.ReadString() + ":";
            return MpWriter.One(m is null ? null : IdentifiersOf(m).FirstOrDefault(i => i.StartsWith(type, StringComparison.OrdinalIgnoreCase)));
        });
        Define("IsPlayerAceAllowed", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            string ace = a.ReadString();
            // An order that is for anybody counts as permission, as in FiveM.
            bool open = ace.StartsWith("command.", StringComparison.OrdinalIgnoreCase) && _commands.TryGetValue(ace[8..], out Command? c) && !c.Restricted;
            return MpWriter.One(m is not null && (open || May(m, ace)));
        });
        Define("DropPlayer", (ResourceVm vm, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            string reason = a.End ? "" : a.ReadString();
            if (m is not null && _visitors.TryGetValue(m.Number, out Visitor? v)) Finish(v, false, reason);
            else if (m is not null) _s.Drop(m.Id, reason.Length > 0 ? reason : $"dropped by {vm.Name}");
            return Nothing;
        });
        Define("GetPlayerRoutingBucket", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? SeenOf(m)?.Bucket ?? 0 : 0)));
        Define("SetPlayerRoutingBucket", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            long bucket = a.ReadInt();
            // Whoever is leaving would find themselves there the next time that they enter.
            if (m is not null && !ReferenceEquals(m, _leaving) && bucket is >= 0 and <= int.MaxValue) _s.SetBucket(m.Id, (int)bucket);
            return Nothing;
        });
    }

    // ---------------------------------------------------------------- resources and settings

    private void DefineResources()
    {
        Define("GetNumResources", (ResourceVm _, ref MpReader _) => MpWriter.One((long)_s.ResourceNames().Count));
        Define("GetResourceByFindIndex", (ResourceVm _, ref MpReader a) => MpWriter.One(_s.ResourceNames().ElementAtOrDefault((int)a.ReadInt())));
        Define("GetResourceState", (ResourceVm _, ref MpReader a) =>
        {
            string id = a.ReadString();
            return MpWriter.One(Find(id) is not null ? "started" : _s.FindResource(id) is not null ? "stopped" : "missing");
        });
        Define("GetResourceMetadata", (ResourceVm _, ref MpReader a) =>
        {
            string id = a.ReadString(), key = a.ReadString();
            long index = a.End || a.NextIsNil ? 0 : a.ReadInt();
            ParsedResourceManifest? m = Find(id)?.Manifest ?? _s.FindResource(id)?.Manifest;
            return MpWriter.One(m?.Metadata.At(key, index));
        });
        Define("GetNumResourceMetadata", (ResourceVm _, ref MpReader a) =>
        {
            string id = a.ReadString(), key = a.ReadString();
            return MpWriter.One((long)((Find(id)?.Manifest ?? _s.FindResource(id)?.Manifest)?.Metadata.CountOf(key) ?? 0));
        });
        Define("LoadResourceFile", (ResourceVm _, ref MpReader a) =>
        {
            string id = a.ReadString(), file = a.ReadString().TrimStart('/', '\\');
            string? directory = Find(id)?.Directory ?? _s.FindResource(id)?.Directory;
            string? path = directory is null ? null : ManifestParser.SafePath(directory, file);
            if (path is null || new FileInfo(path).Length > ScriptPackages.MaxScriptBytes) return MpWriter.OneRaw(MpWriter.Nil);
            return new MpWriter().Array(1).TextBytes(File.ReadAllBytes(path)).ToArray();
        });
        foreach ((string name, bool run) in new[] { ("StartResource", true), ("EnsureResource", true), ("StopResource", false) })
            Define(name, (ResourceVm vm, ref MpReader a) =>
            {
                string id = a.ReadString();
                bool allowed = _s.Ace.IsAllowed($"resource.{vm.Name}", run ? "command.start" : "command.stop");
                if (!allowed) _s.Log("WARN", $"script:{vm.Name}", $"{name}('{id}') needs: add_ace resource.{vm.Name} command.{(run ? "start" : "stop")} allow");
                return MpWriter.One(allowed && _s.ControlResource(id, run));
            });

        Define("GetConvar", (ResourceVm _, ref MpReader a) =>
        {
            string name = a.ReadString();
            return _convars.TryGetValue(name, out var v) ? MpWriter.One(v.Value) : MpWriter.OneRaw(a.ReadRaw());
        });
        Define("GetConvarInt", (ResourceVm _, ref MpReader a) =>
        {
            string name = a.ReadString();
            return _convars.TryGetValue(name, out var v) && long.TryParse(v.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? MpWriter.One(n) : MpWriter.OneRaw(a.ReadRaw());
        });
        foreach ((string name, bool replicated) in new[] { ("SetConvar", false), ("SetConvarReplicated", true) })
            Define(name, (ResourceVm _, ref MpReader a) =>
            {
                string key = a.ReadString();
                SetConvar(key, a.ReadString(), replicated || (_convars.TryGetValue(key, out var old) && old.Replicated));
                return Nothing;
            });
    }

    /// <summary>Call it from the thread of the scripts.</summary>
    public void SetConvar(string name, string value, bool replicated)
    {
        if (name.Length is 0 or > 128 || Encoding.UTF8.GetByteCount(value) > ushort.MaxValue) throw new ScriptCallException("the convar is too long");
        _convars[name] = (value, replicated);
        if (name.Equals(PvpService.Setting, StringComparison.OrdinalIgnoreCase) || name.Equals(PvpService.SettingOfViMp, StringComparison.OrdinalIgnoreCase))
        {
            if (PvpService.Parse(value) is { } rule) _s.Pvp.Rule = rule;
            else _s.Log("WARN", "scripts", $"{name}: '{value}' is not on, opt-in, teams or off");
        }
        if (name.Equals(LoadScreenSetting, StringComparison.OrdinalIgnoreCase)) ChooseLoadScreen();
        if (name.Equals(RadioSetting, StringComparison.OrdinalIgnoreCase)) ChooseRadio();
        if (name.Equals(SeatsSetting, StringComparison.OrdinalIgnoreCase) && !SeatsOn) EveryoneUp();
        if (replicated) Broadcast(ConvarMessage(name, value));
        foreach (uint instance in _convarWatchers.ToArray())
            if (Find(instance) is { } r) Whisper(r, "#convar", new MpWriter().Array(1).Text(name));
    }

    // ---------------------------------------------------------------- what stays saved

    private void DefineStorage()
    {
        Define("GetResourceKvpString", (ResourceVm vm, ref MpReader a) => MpWriter.One(_s.Kvp.GetString(vm.Name, a.ReadString())));
        Define("GetResourceKvpInt", (ResourceVm vm, ref MpReader a) => MpWriter.One(_s.Kvp.GetInt(vm.Name, a.ReadString()) ?? 0L));
        Define("GetResourceKvpFloat", (ResourceVm vm, ref MpReader a) => MpWriter.One(_s.Kvp.GetFloat(vm.Name, a.ReadString()) ?? 0.0));
        Define("SetResourceKvp", (ResourceVm vm, ref MpReader a) => { SaveKvp(vm, a.ReadString(), a.ReadString()); return Nothing; });
        Define("SetResourceKvpInt", (ResourceVm vm, ref MpReader a) => { SaveKvp(vm, a.ReadString(), a.ReadInt().ToString(CultureInfo.InvariantCulture)); return Nothing; });
        Define("SetResourceKvpFloat", (ResourceVm vm, ref MpReader a) => { SaveKvp(vm, a.ReadString(), a.ReadNumber().ToString("R", CultureInfo.InvariantCulture)); return Nothing; });
        Define("DeleteResourceKvp", (ResourceVm vm, ref MpReader a) => { _s.Kvp.Delete(vm.Name, a.ReadString()); return Nothing; });
        Define("StartFindKvp", (ResourceVm vm, ref MpReader a) =>
        {
            if (_finds.Count >= 64) throw new ScriptCallException("too many searches left open: EndFindKvp closes them");
            _finds[++_lastFind] = new Queue<string>(_s.Kvp.FindPrefix(vm.Name, a.ReadString()).Select(row => row.Key));
            return MpWriter.One(_lastFind);
        });
        Define("FindKvp", (ResourceVm _, ref MpReader a) => MpWriter.One(_finds.TryGetValue(a.ReadInt(), out Queue<string>? q) && q.TryDequeue(out string? key) ? key : null));
        Define("EndFindKvp", (ResourceVm _, ref MpReader a) => { _finds.Remove(a.ReadInt()); return Nothing; });
    }

    private void SaveKvp(ResourceVm vm, string key, string value)
    {
        if (key.Length is 0 or > 256) throw new ScriptCallException("the key is empty or too long");
        long used = _s.Kvp.FindPrefix(vm.Name).Where(row => row.Key != key).Sum(row => (long)row.Key.Length + row.Value.Length);
        if (used + key.Length + value.Length > MaxKvpBytes) throw new ScriptCallException($"this resource has already saved {MaxKvpBytes >> 20} MB");
        _s.Kvp.SetString(vm.Name, key, value);
    }
}
