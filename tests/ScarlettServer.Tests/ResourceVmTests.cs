using System.Diagnostics;
using System.Text;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The engine that runs one resource, and everything that a hostile one could try against it.</summary>
public sealed partial class ResourceVmTests
{
    /// <summary>Several machines that can call each other, without the rest of the server.</summary>
    private sealed class Bench : IResourceVmHost, IDisposable
    {
        private readonly Dictionary<string, ResourceVm> _vms = new();
        private readonly Dictionary<long, (ResourceVm Caller, long Ticket)> _pending = new();
        private readonly Dictionary<(string, string), byte[]> _bags = new();
        private long _lastTicket;
        public readonly List<string> Log = new();
        public ulong Now = 1000;

        public ResourceVm Add(string name, string code = "", ResourceVmLimits? limits = null, bool server = true)
        {
            var vm = new ResourceVm(name, (uint)_vms.Count + 1, server, limits ?? new ResourceVmLimits(SliceMs: 100, LoadMs: 300), this);
            _vms[name] = vm;
            if (code.Length > 0) Assert.True(Run(vm, code, out string error), error + "\n" + string.Join("\n", Log));
            return vm;
        }
        public bool Run(ResourceVm vm, string code, out string error, string file = "test.lua") => vm.Load(file, Encoding.UTF8.GetBytes(code), Now, out error);
        /// <summary>Moves the clock and runs everything that is due, like the server does. Returns when there is work again.</summary>
        public ulong Step(ulong ms = 0)
        {
            Now += ms;
            ulong next = 0;
            for (int i = 0; i < 100 && next <= Now; i++) next = _vms.Values.ToList().Min(vm => vm.Tick(Now, 0));
            return next;
        }
        public string Said => string.Join("|", Log);
        public void Dispose() { foreach (var vm in _vms.Values) vm.Dispose(); }

        public byte[] OnHostCall(ResourceVm vm, HostCall call, byte[] raw)
        {
            var args = new MpReader(raw);
            args.ReadArrayHeader();
            switch (call)
            {
                case HostCall.Log: args.ReadInt(); Log.Add(args.ReadString()); if (Log[^1] == "away") Thread.Sleep(60); return MpWriter.Nothing;
                case HostCall.Emit:
                {
                    byte[] told = new MpWriter().Array(4).Text(args.ReadString()).Text("").Bool(false).TextBytes(args.ReadBytes()).ToArray();
                    foreach (var other in _vms.Values.ToList()) other.Enter(VmEntry.Event, told, Now, out _);
                    return MpWriter.One(true);
                }
                case HostCall.CallExport:
                {
                    if (!_vms.TryGetValue(args.ReadString(), out ResourceVm? to)) return MpWriter.One(0L);
                    return Forward(vm, to, VmEntry.Export, new MpWriter().Array(3).Text(args.ReadString()).TextBytes(args.ReadBytes()));
                }
                case HostCall.CallRef:
                {
                    long instance = args.ReadInt();
                    ResourceVm? to = _vms.Values.FirstOrDefault(v => v.Instance == instance);
                    return to is null ? MpWriter.One(0L) : Forward(vm, to, VmEntry.Ref, new MpWriter().Array(3).Int(args.ReadInt()).TextBytes(args.ReadBytes()));
                }
                case HostCall.Resolve:
                {
                    (ResourceVm caller, long ticket) = _pending[args.ReadInt()];
                    caller.Enter(VmEntry.Resolve, new MpWriter().Array(3).Int(ticket).Bool(args.ReadTruth()).Raw(args.ReadRaw()).ToArray(), Now, out _);
                    return MpWriter.Nothing;
                }
                case HostCall.Hold:
                {
                    long instance = args.ReadInt();
                    _vms.Values.FirstOrDefault(v => v.Instance == instance)?.Hold((uint)args.ReadInt(), (int)args.ReadInt());
                    return MpWriter.Nothing;
                }
                case HostCall.Find: return args.ReadString() switch { "Fail" => MpWriter.One(7L), "ScarlettAnswerPage" => MpWriter.One(8L), _ => MpWriter.OneRaw(MpWriter.Nil) };
                case HostCall.Invoke when args.ReadInt() == 8: Log.Add($"page {args.ReadInt()} {args.ReadInt()} {(args.ReadRaw().Length > 1 ? args.ReadString() : "")}"); return MpWriter.Nothing;
                case HostCall.Invoke: throw new ScriptCallException("it failed on purpose");
                case HostCall.BagGet: return _bags.TryGetValue((args.ReadString(), args.ReadString()), out byte[]? v) ? MpWriter.OneRaw(v) : MpWriter.OneRaw(MpWriter.Nil);
                case HostCall.BagSet: _bags[(args.ReadString(), args.ReadString())] = args.ReadRaw().ToArray(); return MpWriter.Nothing;
                default: return MpWriter.Nothing;
            }
        }

        private byte[] Forward(ResourceVm from, ResourceVm to, VmEntry entry, MpWriter args)
        {
            long ticket = ++_lastTicket;
            _pending[ticket] = (from, ticket);
            byte[]? result = to.Enter(entry, args.Int(ticket).ToArray(), Now, out string error);
            if (result is null) return new MpWriter().Array(2).Int((long)CallState.Failed).Text(error).ToArray();
            var r = new MpReader(result);
            r.ReadArrayHeader();
            long state = r.ReadInt();
            return state == (long)CallState.Waiting ? new MpWriter().Array(2).Int(state).Int(ticket).ToArray() : result;
        }
    }

    /// <summary>Several servers in one process, each with its thread: the answers of one never go to another. It took the process down.</summary>
    [Fact]
    public void SeveralServers_AnswerTheirOwn()
    {
        var wrong = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Thread[] servers = [.. Enumerable.Range(0, 4).Select(n => new Thread(() =>
        {
            using var bench = new Bench();
            bench.Add("bank", "exports('account', function(a) return { add = function(b) print('adding') return a + b end } end)");
            bench.Add("shop", "AddEventHandler('buy', function(n) TriggerEvent('bought', exports.bank:account(n).add(1000)) end)\nAddEventHandler('bought', function(n) GlobalState.last = n print('sum ' .. GlobalState.last) end)");
            for (int i = 0; i < 5000; i++)
            {
                bench.Log.Clear();
                bench.OnHostCall(null!, HostCall.Emit, new MpWriter().Array(2).Text("buy").TextBytes(new MpWriter().Array(1).Int(i * 10 + n).ToArray()).ToArray());
                if (bench.Said != $"adding|sum {i * 10 + n + 1000}") wrong.Enqueue($"{n}, {i}: {bench.Said}");
            }
        }))];
        foreach (Thread t in servers) t.Start();
        foreach (Thread t in servers) t.Join();
        Assert.True(wrong.IsEmpty, string.Join("\n", wrong.Take(5)));
    }

    /// <summary>Tables that the resources of FiveM share: with classes that are their own index, and with the functions of its Lua.</summary>
    [Fact]
    public void TablesOfFiveM_TravelAndHaveTheirFunctions()
    {
        using var bench = new Bench();
        bench.Add("es_extended", """
            local Class = {} ; Class.__index = Class
            function Class:new() return setmetatable({}, self) end
            Shared = { Class = Class, Money = 5, Deep = { Up = {} }, Same = {} }
            Shared.Deep.Up.Shared = Shared
            Shared.Twice = { Shared.Same, Shared.Same }
            exports('get', function() return Shared end)
            """);
        bench.Add("shop", """
            CreateThread(function()
                local got = exports.es_extended:get()
                print(got.Money, type(got.Class.new), got.Class.__index, got.Deep.Up.Shared, #got.Twice, type(got.Twice[2]))
            end)
            local a = { 1, 2, x = { 3 } }
            local b = table.clone(a)
            b[1] = 9
            print(a[1], b[1], b[2], b.x == a.x, table.wipe(b) == b, next(b), #a)
            local function here(one, two) return debug.getinfo(1, 'S').source, debug.getinfo(2, 'l').currentline > 0, debug.getinfo(99) end
            print(here())
            print(debug.getinfo(here, 'u').nparams, debug.getinfo(here, 'S').what, debug.getinfo(here, 'f').func == here, debug.getinfo(print, 'f').func == print, pcall(debug.getinfo, 1, 'z'))
            print(debug.getlocal, debug.sethook, debug.getupvalue, debug.getregistry, pcall(table.clone, 5))
            """);
        bench.Step(10);
        Assert.Equal([
            "1\t9\t2\ttrue\ttrue\tnil\t2",
            "@test.lua\ttrue\tnil",
            "2\tLua\ttrue\tfalse\tfalse\tbad argument #2 to '?' (invalid option)",
            "nil\tnil\tnil\tnil\tfalse\tbad argument #1 to 'table.clone' (table expected, got number)",
            "5\tfunction\tnil\tnil\t2\ttable"], bench.Log);
    }

    [Fact]
    public void Script_HasTheUsualTools_AndNothingThatTouchesTheComputer()
    {
        using var b = new Bench();
        b.Add("a", """
            for _, name in ipairs({ "package", "loadfile", "dofile", "warn" }) do assert(_G[name] == nil, name) end
            assert(next(io) == "readdir" and next(io, "readdir") == nil and not pcall(require, "os"))  -- a list of names, and the files of a resource
            assert(os.execute == nil and os.remove == nil and os.getenv == nil and os.exit == nil and os.rename == nil and os.tmpname == nil)
            assert(string.dump == nil and debug.getregistry == nil and debug.sethook == nil and debug.getupvalue == nil)
            assert(type(os.time()) == "number" and os.date("!%Y", 0) == "1970" and os.time({ year = 2026, month = 12, day = 23 }) > 0)
            assert(not pcall(os.date, "%Ez") and not pcall(os.date, "%"))
            assert(load("\27Lua") == nil and load("return 1 + 1")() == 2 and load("return x", "n", "bt", { x = 5 })() == 5)
            assert(not pcall(setmetatable, {}, { __gc = function() end }))
            assert(getmetatable(_G) == false and not pcall(setmetatable, _G, {}))
            assert(json.encode({ 1, 2, { a = true } }) == '[1,2,{"a":true}]' and json.decode('{"x":[1,2.5]}').x[2] == 2.5)
            assert(json.decode(nil) == nil and select("#", json.decode(nil)) == 1 and not pcall(json.decode, {}))  -- QBCore reads what a new player does not have
            assert(vector3(1, 2, 3).w == nil and vector4(1, 2, 3, 4).w == 4 and vector2(1, 2).nothing == nil)
            assert(GetHashKey("adder") == `adder` and vector3(1, 2, 3).z == 3)
            assert(msgpack.unpack(msgpack.pack({ a = { 1, 2 } })).a[2] == 2)
            assert(GetCurrentResourceName() == "a" and IsDuplicityVersion() and GetGameTimer() == 1000)
            """);
    }

    [Fact]
    public void Threads_WaitInOrder_AndCanBeCancelled()
    {
        using var b = new Bench();
        b.Add("a", """
            CreateThread(function() for i = 1, 3 do print("t" .. i); Wait(100) end end)
            SetTimeout(150, function() print("late") end)
            ClearTimeout(SetTimeout(10, function() print("never") end))
            CreateThread(function() error("broken") end)
            """);
        Assert.Equal(1100UL, b.Step());
        b.Step(100); b.Step(50); b.Step(50); b.Step(100);
        Assert.Equal(new[] { "t1", "t2", "late", "t3" }, b.Log.Where(l => !l.Contains("broken")));
        Assert.Contains(b.Log, l => l.Contains("test.lua:4: broken") && l.Contains("stack traceback"));
        Assert.Equal(ulong.MaxValue, b.Step(100));
    }

    [Theory]
    [InlineData("while true do end")]
    [InlineData("while true do pcall(function() while true do end end) end")]
    [InlineData("local function f() while true do end end while true do xpcall(f, f) end")]
    [InlineData("while true do local co = coroutine.create(function() while true do end end) coroutine.resume(co) end")]
    [InlineData("while true do local co = coroutine.create(function() defer while true do end end while true do end end) coroutine.resume(co) coroutine.close(co) end")]
    [InlineData("defer while true do end end while true do end")]
    [InlineData("local s = ('a'):rep(40) while true do pcall(string.find, s, ('a*'):rep(20) .. 'b') end")]
    [InlineData("local s = ('a'):rep(200000) s:find(('.-'):rep(20) .. 'b')")]
    [InlineData("local s = ('('):rep(2000000) s:gsub('%b()', '')")]
    [InlineData("local t = {} for i = 1, 200000 do t[i] = i % 7 end while true do table.sort(t, function(a, b) return a < b end) end")]
    [InlineData("local s = ('x'):rep(4000000) while true do local r = s .. 'y' end")]
    [InlineData("while true do CreateThread(function() end) end")]
    [InlineData("local t = setmetatable({}, { __index = function() return 1 end, __len = function() return 1 << 40 end }) while true do pcall(table.insert, t, 1, 1) pcall(table.move, t, 1, 1 << 40, 2) end")]
    [InlineData("while true do pcall(string.rep, '', 1 << 60) end")]
    [InlineData("print(table.concat(setmetatable({}, { __index = function() return '' end }), '', 1, 1 << 60))")]
    [InlineData("setmetatable(_G, nil) while true do end")]
    public void Endless_IsCut_WhateverItHidesBehind(string code)
    {
        using var b = new Bench();
        ResourceVm vm = b.Add("a");
        var clock = Stopwatch.StartNew();
        Assert.False(b.Run(vm, code, out _));
        Assert.InRange(clock.ElapsedMilliseconds, 0, 2500);
        Assert.True(b.Run(vm, "print('alive')", out string error), error);
        Assert.Equal("alive", b.Log[^1]);
        b.Step(10);
        b.Log.Clear();
        Assert.True(b.Run(vm, "CreateThread(function() Wait(5) print('again') end)", out _));
        b.Step(); b.Step(5);
        Assert.Contains("again", b.Log);
    }

    [Fact]
    public void ABusyComputer_DoesNotCutAScript_ButItHasALimitToo()
    {
        using var b = new Bench();
        ResourceVm vm = b.Add("a", limits: new ResourceVmLimits(SliceMs: 100, LoadMs: 100), server: false);
        // In "away" the thread does not work, as when other programs have the processor.
        Assert.True(b.Run(vm, "for i = 1, 4 do print('away') for j = 1, 1e4 do end end print('done')", out string error), error);
        Assert.Equal("done", b.Log[^1]);
        Assert.Equal(0u, vm.Stats().Cuts);
        Assert.False(b.Run(vm, "for i = 1, 40 do print('away') for j = 1, 1e4 do end end print('too late')", out error));
        Assert.Contains(b.Log, l => l.Contains("ran for too long"));
        Assert.DoesNotContain("too late", b.Log);
        Assert.InRange(b.Log.Count(l => l == "away"), 7, 20);
        Assert.Equal(1u, vm.Stats().Cuts);
    }

    [Theory]
    [InlineData("local t = {} for i = 1, 1e9 do t[i] = ('x'):rep(1000) .. i end")]
    [InlineData("local s = 'x' while true do s = s .. s end")]
    [InlineData("local t = {} while true do local ok = pcall(function() t[#t + 1] = ('y'):rep(100000) .. #t end) if not ok then error('full') end end")]
    [InlineData("local function f(n) return n == 0 and 0 or 1 + f(n - 1) end f(1e8)")]
    [InlineData("table.create(1 << 30)")]
    [InlineData("local t = {} t[1] = t json.encode(t)")]
    [InlineData("local t = {} for i = 1, 99 do t = { t } end TriggerEvent('x', t)")]
    public void Memory_HasALimit_AndTheMachineSurvives(string code)
    {
        using var b = new Bench();
        ResourceVm vm = b.Add("a", limits: new ResourceVmLimits(8UL << 20, 1500, 1500, 64));
        Assert.False(b.Run(vm, code, out _));
        Assert.True(vm.Stats().PeakMemoryBytes <= 8UL << 20);
        Assert.True(b.Run(vm, "collectgarbage() local t = {} for i = 1, 1000 do t[i] = i end print(#t)", out string error), error);
        Assert.Equal("1000", b.Log[^1]);
    }

    [Fact]
    public void Threads_HaveALimit()
    {
        using var b = new Bench();
        ResourceVm vm = b.Add("a", limits: new ResourceVmLimits(8UL << 20, 100, 100, 16));
        Assert.False(b.Run(vm, "for i = 1, 100 do CreateThread(function() Wait(1e6) end) end", out _));
        Assert.Contains("too many threads", b.Said);
        Assert.Equal(15u, vm.Stats().Threads);
    }

    [Fact]
    public void Exports_AndFunctions_TravelBetweenResources()
    {
        using var b = new Bench();
        b.Add("bank", """
            local balance = 10
            exports("add", function(n, done) balance = balance + n; if done then done(balance, vector3(1, 2, 3)) end return balance, "ok" end)
            exports("slow", function(n) Wait(50) return n * 2 end)
            exports("broken", function() error("no money") end)
            exports("slowly broken", function() Wait(10) error("later") end)
            exports("counter", function() local n = 0 return function() n = n + 1 return n end end)
            """);
        b.Add("shop", """
            local total, word = exports.bank:add(5, function(v, at) print("callback", v, at.y) end)
            print(total, word, exports["bank"].add(1))
            local next = exports.bank:counter()
            next() print("counter", next())
            print(select(2, pcall(function() exports.bank:broken() end)))
            print(select(2, pcall(function() exports.nobody:thing() end)))
            CreateThread(function() print("slow", exports.bank:slow(21)) print(select(2, pcall(function() exports.bank["slowly broken"]() end))) end)
            """);
        b.Step(); b.Step(50); b.Step(10);
        Assert.StartsWith("callback\t15\t2", b.Log[0]);
        Assert.StartsWith("15\tok\t16", b.Log[1]);
        Assert.Equal("counter\t2", b.Log[2]);
        Assert.Contains("no money", b.Log[3]);
        Assert.Contains("there is no export 'thing' in resource 'nobody'", b.Log[4]);
        Assert.Equal("slow\t42", b.Log[5]);
        Assert.Contains("later", b.Log[6]);
    }

    [Fact]
    public void Functions_AreForgotten_WhenNobodyUsesThem()
    {
        using var b = new Bench();
        ResourceVm bank = b.Add("bank", "exports('make', function() return function() return 1 end end)");
        ResourceVm shop = b.Add("shop", "keep = exports.bank:make() for i = 1, 50 do exports.bank:make() end");
        Assert.Equal(51u, bank.Stats().Functions);
        // A full cycle of the collector needs work: the script gives it some.
        Assert.True(b.Run(shop, "for i = 1, 200000 do local t = { i } end", out string error), error);
        b.Step(31000); b.Step(31000);
        Assert.Equal(1u, bank.Stats().Functions);
        Assert.True(b.Run(shop, "assert(keep() == 1)", out error), error);
    }

    [Fact]
    public void Events_ReachEveryResource_AndTheNetworkOnlyWhatWasOpened()
    {
        using var b = new Bench();
        ResourceVm vm = b.Add("a", """
            RegisterNetEvent("open", function(n) print("open", source, n) Wait(10) print("after", n) end)
            local h = AddEventHandler("closed", function(n, f) print("closed", source, n, type(f)) end)
            TriggerEvent("closed", 1, function() end)
            RemoveEventHandler(h)
            TriggerEvent("closed", 2)
            AddEventHandler("closed", function() print("reached") end)
            """);
        byte[] args = new MpWriter().Array(1).Int(7).ToArray();
        long Send(string name) { var r = new MpReader(vm.Enter(VmEntry.Event, new MpWriter().Array(4).Text(name).Int(3).Bool(true).TextBytes(args).ToArray(), b.Now, out _)!); r.ReadArrayHeader(); return r.ReadInt(); }
        Assert.Equal(1, Send("open"));
        Assert.Equal(-1, Send("closed"));
        Assert.Equal(0, Send("unknown"));
        b.Step(10);
        Assert.Equal(new[] { "closed\t\t1\tfunction", "open\t3\t7", "after\t7" }, b.Log);
        // A function that arrives from the network would name something of ours: it never becomes one.
        args = new MpWriter().Array(1).Raw([0xD7, 14, 1, 0, 0, 0, 1, 0, 0, 0]).ToArray();
        Send("open");
        Assert.Equal("open\t3\tnil", b.Log[3]);
    }

    [Fact]
    public void Promises_Await_AndStateBags()
    {
        using var b = new Bench();
        b.Add("a", """
            CreateThread(function()
                local p = promise.new()
                SetTimeout(20, function() p:resolve("done") end)
                print(Citizen.Await(p))
                print(Citizen.Await(promise.all({ promise.new(function(ok) ok(1) end), promise.new(function(ok) ok(2) end) }))[2])
                print(select(2, pcall(Citizen.Await, promise.new(function(_, no) no("rejected") end))))
                print(Citizen.Await(promise.new():resolve(4):next(function(v) return v * 2 end)))
                local other = promise:new()  -- as ESX writes it
                other:resolve(5)
                print(Citizen.Await(other))
            end)
            GlobalState.score = { a = 1 }
            Player(3).state:set("job", "police", true)
            print(GlobalState.score.a, Player(3).state.job, Player("3").state.job, GlobalState.nothing)
            """);
        b.Step(); b.Step(20); b.Step(); b.Step();
        Assert.Equal("1\tpolice\tpolice\tnil|done|2|rejected|8|5", b.Said);
    }

    [Fact]
    public void HostErrors_AreScriptErrors_WithTheLineThatCalled()
    {
        using var b = new Bench();
        ResourceVm vm = b.Add("a", "print(select(2, pcall(function() Fail(1) end)))\nassert(ThisDoesNotExist == nil)");
        Assert.Contains("it failed on purpose", b.Said);
        Assert.False(b.Run(vm, "\n\nFail()", out _));
        Assert.Contains("test.lua:3:", b.Log[^1]);
        Assert.Equal(1u, vm.Stats().Errors);
    }

    [Fact]
    public void Resources_ThatCallEachOtherForever_AreStopped()
    {
        using var b = new Bench();
        b.Add("a", "exports('go', function() return exports.b:go() end)");
        ResourceVm vm = b.Add("b", "exports('go', function() return exports.a:go() end)");
        Assert.False(b.Run(vm, "exports.a:go()", out _));
        Assert.Contains("too many calls between resources", b.Said);
        Assert.False(b.Run(vm, "AddEventHandler('loop', function() TriggerEvent('loop') end) TriggerEvent('loop') error('end')", out _));
    }

    [Fact]
    public void Budget_LeavesTheRestForTheNextTurn_WithoutForgettingAnybody()
    {
        using var b = new Bench();
        ResourceVm vm = b.Add("a", "count = {} for i = 1, 20 do CreateThread(function() while true do local t = os.clock() while os.clock() - t < 0.002 do end count[i] = (count[i] or 0) + 1 Wait(0) end end) end");
        for (int i = 0; i < 100; i++) vm.Tick(++b.Now, 4000);
        Assert.True(b.Run(vm, "local low, high = 1e9, 0 for i = 1, 20 do low, high = math.min(low, count[i] or 0), math.max(high, count[i] or 0) end print(high - low <= 1, low > 0)", out string error), error);
        Assert.Equal("true\ttrue", b.Log[^1]);
    }
}
