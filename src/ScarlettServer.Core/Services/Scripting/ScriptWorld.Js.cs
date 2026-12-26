using System.IO;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The server scripts that are written in JavaScript. They have a machine of their own inside the same resource, run in the thread
/// of the scripts and share events, exports and functions with the ones in Lua.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>JavaScript timers were always looked at this often.</summary>
    private const int JsTurnMs = 50;

    // What the machine itself does not bring. The names are the ones of FiveM, and "@server" is a name that no folder can have.
    private const string JsPrelude = """
        (() => {
            const call = callExport, listen = on, send = emitNet, local = emit;
            globalThis.onNet = globalThis.RegisterNetEvent = globalThis.addNetEventListener = (name, fn) => {
                call("@server", "#net", name);
                if (fn) listen(name, fn);
            };
            globalThis.TriggerEvent = local;
            globalThis.TriggerClientEvent = send;
            // Players at the door: what the handlers get besides the name cannot travel as data.
            const cards = new Map();
            const door = (fn) => (name) => {
                const id = Number(globalThis.source), say = (what, value) => call("@server", "ScarlettDoor", id, what, value ?? null);
                const text = (value) => value === undefined || value === null ? null : String(value);
                return fn(name, (reason) => say("reason", text(reason)), {
                    defer: () => say("defer"), update: (message) => say("update", text(message)),
                    done: (reason) => { cards.delete(id); say("done", text(reason)); },
                    handover: (data) => say("handover", JSON.stringify(data)),
                    presentCard: (card, answered) => { cards.set(id, answered); say("card", typeof card === "string" ? card : JSON.stringify(card)); },
                });
            };
            globalThis.on = globalThis.addEventListener = globalThis.AddEventHandler = (name, fn, net) => {
                if (net) return onNet(name, fn);
                listen(name, name === "playerConnecting" ? door(fn) : fn);
            };
            listen("#card", (id, raw) => cards.get(id)?.(JSON.parse(raw), raw));
            const mine = exports;  // exports('name', fn) offers one; exports.other.name(...) calls it
            // JavaScript cannot wait for another resource, so the queries of oxmysql are answered here. They give a promise and call the function.
            const cell = (rows, columns) => rows.length ? rows[0][columns[0]] ?? null : null;
            const one = (rows, columns) => !Array.isArray(rows) ? rows.insertId || rows.affectedRows : rows.length > 1 ? rows : columns.length === 1 ? cell(rows, columns) : rows[0] ?? null;
            const shapes = {
                query: (r) => r, execute: (r) => r, fetch: (r) => r, rawExecute: (r) => r, single: (r) => r[0] ?? null, scalar: cell,
                insert: (r) => r.insertId, update: (r) => r.affectedRows, prepare: one, transaction: (r) => r,
            };
            const oxmysql = new Proxy({}, { get: (_, name) => {
                const plain = String(name).replace(/(_async|Sync)$/, ""), shape = shapes[plain];
                if (plain === "isReady" || plain === "awaitConnection") return () => true;
                if (!shape) return undefined;
                return (sql, values, done) => {
                    if (typeof values === "function") [values, done] = [undefined, values];
                    const many = plain === "prepare" && Array.isArray(values?.[0]);
                    const all = call("@server", "ScarlettDbAll", plain === "transaction" ? plain : many ? "many" : "query", sql, values ?? null);
                    if (all.error) { if (done) { console.error(`oxmysql: ${all.error}`); return; } return Promise.reject(new Error(all.error)); }
                    const result = many ? all.value.map(([r, c]) => shape(r, c)) : shape(all.value, all.columns);
                    if (done) setTimeout(() => done(result), 0);
                    return Promise.resolve(result);
                };
            } });
            globalThis.exports = new Proxy(mine, {
                get: (_, resource) => resource === "oxmysql" ? oxmysql : new Proxy({}, { get: (_, name) => (...args) => call(String(resource), String(name), ...args) }),
            });
            for (const name of call("@server", "#names"))
                if (!(name in globalThis)) globalThis[name] = (...args) => call("@server", name, ...args);
        })();
        """;

    private static bool IsJs(string path) => path.EndsWith(".js", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase);

    private bool StartJs(Running r, IReadOnlyList<string> files)
    {
        if (files.Count == 0) return true;
        try { r.Js = new NativeScriptRuntime().CreateVm(ScriptEngineKind.QuickJs, r.Vm.Name, new ScriptVmLimits(), new JsHost(this, r)); }
        catch (InvalidOperationException ex) { Complain(r, ex.Message); return false; }
        bool ok = EvalJs(r, "scarlett", JsPrelude);
        foreach (string file in files)
        {
            if (ScriptPath(file, r.Directory, text => _s.Log("WARN", $"script:{r.Vm.Name}", text)) is { } path) ok &= EvalJs(r, file, File.ReadAllText(path));
        }
        return ok;
    }

    private bool EvalJs(Running r, string name, string code)
    {
        if (r.Js!.Eval(name, code, out string error)) return true;
        Complain(r, $"{name}: {error}");
        return false;
    }

    private void TickJs(Running r, ulong now)
    {
        if (r.Js is null || r.JsNextMs > now) return;
        r.JsNextMs = now + JsTurnMs;
        r.Js.Tick(now, out string error);
        Complain(r, error);
    }

    private void Complain(Running r, string error) { if (error.Length > 0) _s.Log("ERROR", $"script:{r.Vm.Name}", error); }

    /// <summary>A net event only enters where onNet opened it, the same rule as in Lua.</summary>
    private void DeliverToJs(string name, byte[] args, string source, bool net)
    {
        foreach (Running r in _running.ToArray())
        {
            if (r.Js is null || (net && !r.JsNet.Contains(name))) continue;
            r.Js.DispatchEvent(name, source, args, out string error);
            Complain(r, error);
        }
    }

    /// <summary>An export written in JavaScript, in the form in which Lua gives its own. Null when there is none with that name.</summary>
    private static byte[]? ExportOfJs(Running to, string name, byte[] args)
    {
        if (to.Js is null) return null;
        if (to.Js.CallExport(name, args, out byte[] value, out string error))
            return new MpWriter().Array(2).Int((long)CallState.Done).TextBytes(MpWriter.OneRaw(value.Length == 0 ? MpWriter.Nil : value)).ToArray();
        return error == "Export not found" ? null : Failed(error);
    }

    /// <summary>JavaScript functions give one value back.</summary>
    private static byte[] FirstOf(ReadOnlySpan<byte> list)
    {
        var r = new MpReader(list);
        return r.ReadArrayHeader() == 0 ? [0xC0] : r.ReadRaw().ToArray();
    }

    /// <summary>What one machine of JavaScript asks for.</summary>
    private sealed class JsHost(ScriptWorld world, Running self) : IScriptHostSink
    {
        public void OnLog(string resource, int level, string text) =>
            world._s.Log(level switch { 2 => "ERROR", 1 => "WARN", _ => "INFO" }, $"script:{resource}", text);

        public void OnEmitEvent(string resource, string name, int scope, string target, byte[] args)
        {
            try
            {
                if (scope == 0) { world.As(self.Vm, args, a => world.Emit(name, a)); return; }
                // emitNet(name, player, ...): the player is the first of the arguments.
                var a = new MpReader(args);
                int count = a.ReadArrayHeader();
                if (count == 0) { world.Complain(self, $"emitNet('{name}'): the player is missing, or -1 for everybody"); return; }
                long player = a.ReadInt();
                var rest = new MpWriter().Array(count - 1);
                while (!a.End) rest.Raw(a.ReadRaw());
                world.EmitNet(name, player, rest.ToArray());
            }
            catch (Exception ex) when (ex is ScriptCallException or FormatException) { world.Complain(self, $"event '{name}': {ex.Message}"); }
        }

        public bool TryCallExport(string resource, string name, byte[] args, out byte[] value)
        {
            value = [0xC0];
            try
            {
                if (resource == "@server") { value = CallServer(name, args); return true; }
                Running? to = world.Find(resource);
                byte[]? answer = to is null ? null : ExportOfJs(to, name, args) ?? world.As(self.Vm, args,
                    a => world.Enter(to, VmEntry.Export, new MpWriter().Array(3).Text(name).TextBytes(a).Int(++world._lastTicket).ToArray()));
                var r = new MpReader(answer ?? MpWriter.One((long)CallState.Missing));
                r.ReadArrayHeader();
                switch ((CallState)r.ReadInt())
                {
                    case CallState.Done: value = FirstOf(r.ReadBytes()); return true;
                    case CallState.Failed: world.Complain(self, r.ReadString()); return false;
                    case CallState.Waiting: world.Complain(self, $"export '{name}' of '{resource}' has to wait, and JavaScript cannot wait for it"); return false;
                    default: world.Complain(self, $"there is no export '{name}' in '{resource}' (it may not be running)"); return false;
                }
            }
            catch (Exception ex) when (ex is ScriptCallException or FormatException) { world.Complain(self, $"{name}: {ex.Message}"); return false; }
        }

        private byte[] CallServer(string name, byte[] args)
        {
            var a = new MpReader(args);
            a.ReadArrayHeader();
            if (name == "#net") { self.JsNet.Add(a.ReadString()); return [0xC0]; }
            if (name == "#names")
            {
                var names = new MpWriter().Array(world._functionIds.Count);
                foreach (string known in world._functionIds.Keys) names.Text(known);
                return names.ToArray();
            }
            return world._functionIds.TryGetValue(name, out int id) ? FirstOf(world._functions[id](self.Vm, ref a)) : throw new ScriptCallException("unknown function");
        }

        public string? OnStateBagGet(string bag, string key) => null;  // no script reaches these two: the functions of the server do it
        public void OnStateBagSet(string bag, string key, string json, bool replicated) { }
        public string? OnKvpGet(string resource, string key) => world._s.Kvp.GetString(resource, key);
        public void OnKvpSet(string resource, string key, string value) => world._s.Kvp.SetString(resource, key, value);
        public bool OnAceCheck(string principal, string ace) => world._s.Ace.IsAllowed(principal, ace);
    }
}
