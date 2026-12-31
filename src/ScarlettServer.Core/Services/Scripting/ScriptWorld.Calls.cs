using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>What a machine asks for: events, exports, functions of other resources, state bags and commands.</summary>
public sealed partial class ScriptWorld
{
    private delegate byte[] Function(ResourceVm vm, ref MpReader args);
    private sealed record Call(uint Caller, uint Target, long Ticket);

    private readonly Dictionary<string, int> _functionIds = new(StringComparer.Ordinal);
    private readonly List<Function> _functions = [];
    private readonly Dictionary<string, HashSet<uint>> _listeners = new(StringComparer.Ordinal);
    private readonly Dictionary<long, Call> _calls = [];
    private readonly Stack<bool> _cancelled = new();
    private readonly Stack<string> _invoking = new();
    private long _lastTicket;
    private bool _lastCancelled;

    private static byte[] Nothing => MpWriter.Nothing;

    byte[] IResourceVmHost.OnHostCall(ResourceVm vm, HostCall call, byte[] raw)
    {
        var a = new MpReader(raw);
        a.ReadArrayHeader();
        switch (call)
        {
            case HostCall.Log:
                long level = a.ReadInt();
                _s.Log(level switch { 2 => "ERROR", 1 => "WARN", _ => "INFO" }, $"script:{vm.Name}", a.ReadString());
                return Nothing;
            case HostCall.Emit:
                string name = a.ReadString();
                return MpWriter.One(As(vm, a.ReadBytes().ToArray(), args => Emit(name, args)));
            case HostCall.EmitNet: return EmitNet(a.ReadString(), a.ReadInt(), a.ReadBytes().ToArray());
            case HostCall.Listen:
                string listened = a.ReadString();
                if (!_listeners.TryGetValue(listened, out HashSet<uint>? who)) _listeners[listened] = who = [];
                if (a.ReadTruth()) who.Add(vm.Instance);
                else if (who.Remove(vm.Instance) && who.Count == 0) _listeners.Remove(listened);
                return Nothing;
            case HostCall.CallExport:
                Running? target = Find(a.ReadString());
                string export = a.ReadString();
                byte[] passed = a.ReadBytes().ToArray();
                return Forward(vm, target, VmEntry.Export, new MpWriter().Array(3).Text(export).TextBytes(passed));
            case HostCall.CallRef:
                Running? owner = Find((uint)a.ReadInt());
                return Forward(vm, owner, VmEntry.Ref, new MpWriter().Array(3).Raw(a.ReadRaw()).Raw(a.ReadRaw()));
            case HostCall.Resolve: return Resolve(vm, ref a);
            case HostCall.Hold:
                Find((uint)a.ReadInt())?.Vm.Hold((uint)a.ReadInt(), (int)a.ReadInt());
                return Nothing;
            case HostCall.Find:
                string wanted = a.ReadString();
                return _functionIds.TryGetValue(wanted, out int id) || (vm.Dialect == ScriptDialect.FiveM && _idleIds.TryGetValue(wanted, out id)) ? MpWriter.One((long)id) : MpWriter.OneRaw(MpWriter.Nil);
            case HostCall.Invoke:
                long number = a.ReadInt();
                return number >= 0 && number < _functions.Count ? _functions[(int)number](vm, ref a) : throw new ScriptCallException("unknown function");
            case HostCall.BagGet: return MpWriter.OneRaw(BagGet(a.ReadString(), a.ReadString()));
            case HostCall.BagSet:
                string bag = a.ReadString(), key = a.ReadString();
                byte[] value = a.ReadRaw().ToArray();
                BagSet(bag, key, value, a.ReadTruth());
                return Nothing;
            case HostCall.BagWatch:
                if (a.ReadTruth()) _bagWatchers.Add(vm.Instance); else _bagWatchers.Remove(vm.Instance);
                return Nothing;
            case HostCall.Command:
                RegisterCommand(vm, a.ReadString(), a.ReadTruth());
                return Nothing;
            default: throw new ScriptCallException("unknown call");
        }
    }

    /// <summary>Remembers who is calling, for GetInvokingResource.</summary>
    private T As<T>(ResourceVm vm, byte[] args, Func<byte[], T> action)
    {
        _invoking.Push(vm.Name);
        try { return action(args); }
        finally { _invoking.Pop(); }
    }

    /// <summary>Runs the handlers of a local event now. False when one of them cancelled it.</summary>
    private bool Emit(string name, byte[] args) => Deliver(name, args, null, net: false);

    /// <summary>With net, only the resources that opened the event with RegisterNetEvent get it.</summary>
    private bool Deliver(string name, byte[] args, int? player, bool net)
    {
        _cancelled.Push(false);
        DeliverToAll(name, args, player, net);
        _lastCancelled = _cancelled.Pop();
        return !_lastCancelled;
    }

    private void DeliverToAll(string name, byte[] args, int? player, bool net)
    {
        if (!_listeners.TryGetValue(name, out HashSet<uint>? who)) return;
        var entry = new MpWriter().Array(4).Text(name);
        if (player is { } source) entry.Int(source); else entry.Text("");
        byte[] message = entry.Bool(net).TextBytes(args).ToArray();
        foreach (uint instance in who.ToArray())
            if (Find(instance) is { } r) Enter(r, VmEntry.Event, message);
    }

    private byte[]? Enter(Running r, VmEntry entry, byte[] args)
    {
        byte[]? result = r.Vm.Enter(entry, args, Now, out string error);
        Touch(r);
        if (result is null) _s.Log("ERROR", $"script:{r.Vm.Name}", error);
        return result;
    }

    private byte[] Forward(ResourceVm from, Running? to, VmEntry entry, MpWriter args)
    {
        if (to is null) return MpWriter.One((long)CallState.Missing);
        long ticket = ++_lastTicket;
        _calls[ticket] = new Call(from.Instance, to.Vm.Instance, ticket);
        byte[]? result = As(from, args.Int(ticket).ToArray(), a => to.Vm.Enter(entry, a, Now, out string error) ?? Failed(error));
        Touch(to);
        var r = new MpReader(result);
        r.ReadArrayHeader();
        if (r.ReadInt() == (long)CallState.Waiting) return new MpWriter().Array(2).Int((long)CallState.Waiting).Int(ticket).ToArray();
        _calls.Remove(ticket);
        return result;
    }

    private static byte[] Failed(string error) => new MpWriter().Array(2).Int((long)CallState.Failed).Text(error).ToArray();

    private byte[] Resolve(ResourceVm vm, ref MpReader a)
    {
        long ticket = a.ReadInt();
        // Only the machine that was called may answer.
        if (!_calls.TryGetValue(ticket, out Call? call) || call.Target != vm.Instance) return Nothing;
        _calls.Remove(ticket);
        byte[] message = new MpWriter().Array(3).Int(ticket).Bool(a.ReadTruth()).Raw(a.ReadRaw()).ToArray();
        if (Find(call.Caller) is { } caller) Enter(caller, VmEntry.Resolve, message);
        return Nothing;
    }

    /// <summary>A machine is gone: whoever waited for it gets an error, and nothing of it is left.</summary>
    private void ForgetMachine(Running r)
    {
        uint instance = r.Vm.Instance;
        foreach ((string name, HashSet<uint> who) in _listeners.ToArray())
            if (who.Remove(instance) && who.Count == 0) _listeners.Remove(name);
        _bagWatchers.Remove(instance);
        foreach ((string name, Command c) in _commands.ToArray())
            if (Without(c, instance) is not { } left) _commands.TryRemove(name, out _);
            else if (left != c) _commands[name] = left;
        foreach (Call call in _calls.Values.Where(c => c.Target == instance || c.Caller == instance).ToArray())
        {
            _calls.Remove(call.Ticket);
            if (call.Caller != instance && Find(call.Caller) is { } caller)
                Enter(caller, VmEntry.Resolve, new MpWriter().Array(3).Int(call.Ticket).Bool(false).Text($"resource '{r.Vm.Name}' stopped before answering").ToArray());
        }
    }

    // ---------------------------------------------------------------- commands

    /// <param name="Under">Another resource that had already registered the same one: it has it again when this one stops.</param>
    private sealed record Command(string Name, uint Instance, bool Restricted, Command? Under);
    private static Command? Without(Command? c, uint instance) =>
        c is null ? null : c.Instance == instance ? Without(c.Under, instance) : c.Under is null ? c : c with { Under = Without(c.Under, instance) };
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Command> _commands = new(StringComparer.OrdinalIgnoreCase);

    private void RegisterCommand(ResourceVm vm, string name, bool restricted)
    {
        if (name.Length is 0 or > 64 || name.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) throw new ScriptCallException("a command is one word of up to 64 letters");
        _commands[name] = new Command(name, vm.Instance, restricted, Without(_commands.GetValueOrDefault(name), vm.Instance));
    }

    /// <summary>From any thread.</summary>
    public bool HasCommand(string name) => _commands.ContainsKey(name);

    /// <summary>Runs a command of a script, from the console: it may do everything.</summary>
    public bool RunCommand(string line, int source) => RunCommand(line, source, null);

    public static bool IsRule(string name) => name.ToLowerInvariant() is "add_ace" or "remove_ace" or "add_principal" or "remove_principal";

    /// <summary>The rules of who may do what, as the console and the resources of FiveM write them. They last until the server stops.</summary>
    public bool RunRule(string line)
    {
        List<string> w = ServerCfgParser.TokenizeLine(line.TrimStart('/').Trim());
        bool allow = w.Count > 3 && w[3].Equals("allow", StringComparison.OrdinalIgnoreCase);
        switch (w.Count == 0 ? "" : w[0].ToLowerInvariant())
        {
            case "add_ace" when w.Count > 3: _s.Ace.AddAce(w[1], w[2], allow, persist: false); return true;
            case "remove_ace" when w.Count > 2: _s.Ace.RemoveAce(w[1], w[2], w.Count > 3 ? allow : null, persist: false); return true;
            case "add_principal" when w.Count > 2: _s.Ace.AddPrincipal(w[1], w[2], persist: false); return true;
            case "remove_principal" when w.Count > 2: _s.Ace.RemovePrincipal(w[1], w[2], persist: false); return true;
            default: return false;
        }
    }

    private bool RunCommand(string line, int source, Member? who)
    {
        string text = line.TrimStart('/').Trim();
        List<string> words = ServerCfgParser.TokenizeLine(text);
        if (words.Count == 0 || !_commands.TryGetValue(words[0], out Command? c) || Find(c.Instance) is not { } r) return false;
        if (who is not null && c.Restricted && !May(who, $"command.{c.Name}"))
        {
            _s.Log("WARN", $"script:{r.Vm.Name}", $"{who.Name} is not allowed to use /{c.Name}");
            Answer(who, I18n.F("str.chat.not_allowed", c.Name));
            return true;
        }
        var args = new MpWriter().Array(4).Text(c.Name).Int(source).Array(words.Count - 1);
        foreach (string word in words.Skip(1)) args.Text(word);
        Enter(r, VmEntry.Command, args.Text(text).ToArray());
        return true;
    }
}
