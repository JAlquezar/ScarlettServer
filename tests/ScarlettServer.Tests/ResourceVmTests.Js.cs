using System.Diagnostics;
using System.Text;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>JavaScript inside the same resources: what it shares with Lua, and what a hostile script could try.</summary>
public sealed partial class ResourceVmTests
{
    private static ResourceVm Js(Bench bench, string name, string js, string lua = "", bool server = true, ResourceVmLimits? limits = null)
    {
        ResourceVm vm = bench.Add(name, lua, limits, server);
        Assert.True(bench.Run(vm, js, out string error, "test.js"), error + "\n" + bench.Said);
        return vm;
    }
    private static void Tell(Bench bench, string name, Func<MpWriter, MpWriter>? args = null) =>
        bench.OnHostCall(null!, HostCall.Emit, new MpWriter().Array(2).Text(name).TextBytes((args ?? (w => w.Array(0)))(new MpWriter()).ToArray()).ToArray());

    [Fact]
    public void Js_HasTheUsualTools_AndNothingThatTouchesTheComputer()
    {
        using var bench = new Bench();
        Js(bench, "tools", """
            const has = (n) => typeof globalThis[n];
            console.log(['setTimeout', 'on', 'emitNet', 'exports', 'GetHashKey', 'vector3', 'Wait'].map(has).join());
            console.log(['process', 'std', 'os', 'fetch', 'XMLHttpRequest', 'WebAssembly', 'Worker', 'print2'].map(has).join());
            try { require('fs'); } catch (e) { console.log(e.message.includes('Node.js')); }
            import('fs').then(() => console.log('MODULE'), () => console.log('no modules'));
            console.log({ a: [1, { b: 'x' }], n: null }, [1n, () => 1], undefined, new Map([['k', 1]]));
            const round = { me: 1 }; round.self = round; console.log(round);
            try { NothingLikeThis(1); } catch (e) { console.log(e.name, typeof NothingLikeThis); }
            """);
        bench.Step(5);
        Assert.Equal("function,function,function,function,function,function,function|undefined,undefined,undefined,undefined,undefined,undefined,undefined,undefined|true" +
            "|{\"a\":[1,{\"b\":\"x\"}],\"n\":null} [\"1\",\"[function ]\"] undefined {\"k\":1}|{\"me\":1,\"self\":\"[again]\"}|TypeError undefined|no modules", bench.Said);
    }

    [Fact]
    public void Js_ValuesTravelToLuaAndBack_AsTheyWere()
    {
        using var bench = new Bench();
        bench.Add("lua", """
            exports('kind', function(v) return type(v) .. ':' .. (type(v) == 'table' and json.encode(v) or tostring(v)) end)
            exports('same', function(...) return ... end)
            exports('two', function() return 1, 'b' end)
            exports('point', function() return vector3(1.5, 2.0, -3.0) end)
            """);
        Js(bench, "js", """
            const kind = (v) => exports.lua.kind(v), same = (v) => exports.lua.same(v);
            console.log(kind(5), kind(5.5), kind(-3), kind(2 ** 40), kind(true), kind(null), kind(undefined));
            console.log(kind([1, 2, 3]), kind({ a: 1 }), kind('ñandú ü'), kind(new Date(1234)), kind(new Uint8Array([65, 66])));
            console.log(kind(9007199254740993n), typeof same(9007199254740993n), same(9007199254740993n) === 9007199254740993n);
            console.log(kind(vector3(1, 2, 3)), same(vector3(4, 5, 6)).z, Array.isArray(same(vector2(1, 2))), same(vector2(1, 2)) + '');
            const p = exports.lua.point(); console.log(p.x, p[1], p.z, p.length);
            console.log(JSON.stringify(exports.lua.two()), exports.lua.same(), same(1.25), same(-0.5), same('') === '');
            const evil = same(JSON.parse('{"__proto__": {"admin": true}, "x": 1}')); console.log(evil.admin, Object.keys(evil).sort().join(), ({}).admin);
            const loop = { n: 1 }; loop.again = loop; console.log(JSON.stringify(same(loop)));
            let deep = {}; for (let i = 0; i < 200; i++) deep = { deep }; try { same(deep); } catch (e) { console.log(e.message); }
            // A table of Lua with a hole is not a list any more. Without Lua between them, it stays as it was.
            exports('mine', (v) => v);
            console.log(JSON.stringify(same([1, , 3])), JSON.stringify(exports.js.mine([1, , 3])), kind({ f: () => 1 }).startsWith('table'));
            """);
        Assert.Equal(new[]
        {
            "number:5 number:5.5 number:-3 number:1099511627776 boolean:true nil:nil nil:nil",
            "table:[1,2,3] table:{\"a\":1} string:ñandú ü number:1234 string:AB",
            "number:9007199254740993 bigint true",
            "vector3:vector3(1, 2, 3) 6 true 1,2",
            "1.5 2 -3 3",
            "[1,\"b\"] undefined 1.25 -0.5 true",
            "undefined __proto__,x undefined",
            "{\"n\":1}",
            "an object is nested too deep",
            "{\"1\":1,\"3\":3} [1,null,3] true",
        }, bench.Log);
    }

    [Fact]
    public void Js_FunctionsAndPromises_CrossInBothDirections()
    {
        using var bench = new Bench();
        bench.Add("bank", """
            local money = 100
            exports('open', function() return { add = function(n) money = money + n return money end, wait = function(ms) Wait(ms) return money end } end)
            exports('slow', function(n) Wait(50) return n * 2 end)
            exports('fails', function() error('no money') end)
            exports('with', function(cb) return cb(20) + 1 end)
            CreateThread(function() Wait(10) print('lua got', exports.shop:later(3), exports.shop:now(4)) print(pcall(function() return exports.shop:bad() end)) end)
            """);
        Js(bench, "shop", """
            exports('later', async (n) => { await Wait(30); return n * 100; });
            exports('now', async (n) => n + 1);
            exports('bad', async () => { await Wait(1); throw new Error('out of stock'); });
            const account = exports.bank.open();
            console.log('add', account.add(5), exports.bank.with((n) => n * 2));
            try { exports.bank.fails(); } catch (e) { console.log('caught', e.message.includes('no money')); }
            try { exports.bank.nothing(); } catch (e) { console.log(e.message); }
            try { exports.nobody.nothing(); } catch (e) { console.log(e.message); }
            (async () => {
                console.log('slow', await exports.bank.slow(21), await account.wait(5));
                const [a, b] = await Promise.all([exports.bank.slow(1), exports.bank.slow(2)]);
                console.log('both', a, b);
            })();
            """);
        for (int i = 0; i < 60; i++) bench.Step(5);
        Assert.Equal(new[]
        {
            "add 105 41", "caught true", "there is no export 'nothing' in resource 'bank' (its resource may not be running)",
            "there is no export 'nothing' in resource 'nobody' (its resource may not be running)",
        }, bench.Log.Take(4));
        Assert.Contains("lua got\t300\t5", bench.Log);
        Assert.Contains("slow 42 105", bench.Log);
        Assert.Contains("both 2 4", bench.Log);
        Assert.Contains(bench.Log, l => l.StartsWith("false\t") && l.Contains("out of stock"));
    }

    [Fact]
    public void Js_AndLua_InTheSameResource_ShareEventsExportsAndTheLibrary()
    {
        using var bench = new Bench();
        ResourceVm vm = Js(bench, "mixed", """
            on('hello', (who) => { console.log('js', who, JSON.stringify(source)); });
            exports('fromJs', () => 'js here');
            console.log(exports.mixed.fromLua(), GetCurrentResourceName(), typeof MadeInLua, GetHashKey('adder'), joaat('ADDER'));
            console.log(typeof json, 'json' in globalThis, 'GetHashKey' in globalThis);
            GlobalState.score = 7; GlobalState.set('list', [1, 2], true);
            console.log(GlobalState.score, GlobalState.list.length, GlobalState.none);
            Player(3).state.job = 'police'; console.log(Player(3).state.job);
            """, """
            function MadeInLua() end
            AddEventHandler('hello', function(who) print('lua', who, exports.mixed:fromJs()) end)
            exports('fromLua', function() return 'lua here' end)
            """);
        Tell(bench, "hello", w => w.Array(1).Text("Ana"));
        Assert.Equal(new[] { "lua here mixed undefined -1216765807 -1216765807", "undefined false true", "7 2 null", "police", "lua\tAna\tjs here", "js Ana \"\"" }, bench.Log);
        Assert.True(vm.Stats().MemoryBytes > 0);
    }

    [Fact]
    public void Js_EventsFromTheNetwork_NeedToBeOpened_AndBringNoFunctions()
    {
        using var bench = new Bench();
        ResourceVm vm = Js(bench, "net", "on('closed', () => console.log('BAD')); onNet('open', (f, n) => console.log(typeof f, f === null, n, source)); const h = () => console.log('BAD'); on('gone', h); removeEventListener('gone', h);");
        MpWriter Data() => new MpWriter().Array(2).Raw([0xD7, 0x15, 1, 0, 0, 0, 1, 0, 0, 0x40]).Int(5);
        string Enter(string name) => Convert.ToHexString(vm.Enter(VmEntry.Event, new MpWriter().Array(4).Text(name).Text("9").Bool(true).TextBytes(Data().ToArray()).ToArray(), bench.Now, out _)!);
        Assert.Equal("91FF", Enter("closed"));
        Assert.Equal("9101", Enter("open"));
        Assert.Equal("9100", Enter("gone"));
        Assert.Equal("9100", Enter("other"));
        Assert.Equal("object true 5 9", bench.Said);
    }

    [Fact]
    public void Js_Timers_InOrder_AndTheyCanBeStopped()
    {
        using var bench = new Bench();
        Js(bench, "time", """
            const start = GetGameTimer(), at = (n) => console.log(n + '@' + (GetGameTimer() - start));
            setTimeout(at, 30, 'c'); setTimeout(at, 10, 'a'); setImmediate(() => at('now')); setTimeout(() => at('b'), '20');
            const stopped = setTimeout(at, 15, 'BAD'); clearTimeout(stopped); clearTimeout(undefined); clearTimeout(null);
            let n = 0; const every = setInterval(() => { at('i'); if (++n === 2) clearInterval(every); }, 12); every.unref();
            let ticks = 0, inside = 0; const tick = setTick(async () => { inside++; ticks++; await Wait(10); inside--; if (inside !== 0) console.log('BAD'); });
            setTimeout(() => { clearTick(tick); console.log('ticks', ticks > 1 && ticks <= 5); }, 45);
            (async () => { await Wait(5); at('w'); })();
            Promise.resolve().then(() => at('p'));
            """);
        for (int i = 0; i < 80; i++) bench.Step(1);
        Assert.Equal("p@0|now@1|w@5|a@10|i@12|b@20|i@24|c@30|ticks true", bench.Said);
    }

    [Theory]
    [InlineData("while (true) {}")]
    [InlineData("for (;;) { try { while (true) {} } catch { } finally { while (true) {} } }")]
    [InlineData("const f = () => Promise.resolve().then(f); f();")]
    [InlineData("(async () => { while (true) await null; })()")]
    [InlineData("Array.prototype.indexOf.call({ length: 2 ** 53 - 1 }, 1)")]
    [InlineData("Array.prototype.includes.call({ length: 2 ** 53 - 1 }, 1)")]
    [InlineData("Array.prototype.fill.call(new Proxy({ length: 2 ** 53 - 1 }, { set: () => true }), 1)")]
    [InlineData("Array.prototype.reverse.call({ length: 2 ** 53 - 1 })")]
    [InlineData("Array.prototype.copyWithin.call({ length: 2 ** 53 - 1 }, 1, 0)")]
    [InlineData("Array.from({ length: 2 ** 31 })")]
    [InlineData("Array.prototype.join.call({ length: 2 ** 30 }, '')")]
    [InlineData("const a = []; for (let i = 0; i < 3e5; i++) a.push(i * 7919 % 300007); for (;;) a.toSorted();")]
    [InlineData("const a = 'a'.repeat(4e6), b = 'a'.repeat(2e6) + 'b'; for (;;) a.indexOf(b);")]
    [InlineData("const a = 'a'.repeat(4e6), b = 'a'.repeat(2e6) + 'b'; a.replaceAll(b, 'c'); a.lastIndexOf(b); a.includes(b); a.split(b);")]
    [InlineData("/(a+)+$/.test('a'.repeat(60) + 'b')")]
    [InlineData("for (;;) JSON.stringify(Array.from({ length: 1000 }, (_, i) => ({ i })))")]
    [InlineData("for (;;) { try { null.x } catch { } }")]
    [InlineData("function* g() { while (true) yield 1; } for (const x of g()) ;")]
    [InlineData("[...function* () { while (true) yield 1; }()]")]
    [InlineData("const b = new Uint8Array(8e6); for (;;) b.slice().fill(1).indexOf(2)")]
    [InlineData("let n = 3n; for (;;) n = n * n")]
    [InlineData("new Array(2 ** 32 - 1).map(() => 1)")]
    [InlineData("const s = 'x,'.repeat(1e6); for (;;) s.split(',').join('.')")]
    [InlineData("const o = {}; for (let i = 0; i < 1e9; i++) o[i * 97] = 1;")]
    public void Js_Endless_IsCut_WhateverItHidesBehind(string code)
    {
        using var bench = new Bench();
        ResourceVm vm = bench.Add("bad");
        bench.Add("good", "AddEventHandler('ping', function() print('pong') end)");
        var watch = Stopwatch.StartNew();
        bool ended = bench.Run(vm, code, out string error, "test.js");
        long ms = watch.ElapsedMilliseconds;
        Assert.True(ms < 1500, $"{ms} ms: {error}");
        Assert.True(!ended || bench.Said.Length > 0 || ms < 1000, "it did not say anything");
        Tell(bench, "ping");
        Assert.Contains("pong", bench.Log);
        bench.Log.Clear();
        watch.Restart();
        Assert.True(bench.Run(vm, "console.log('alive ' + (1 + 1))", out error, "again.js"), error);
        Assert.Contains("alive 2", bench.Log);
        Assert.True(watch.ElapsedMilliseconds < 1500);
    }

    [Theory]
    [InlineData("const a = []; for (;;) a.push('x'.repeat(1000) + a.length)")]
    [InlineData("let s = 'x'; for (;;) s += s;")]
    [InlineData("new Uint8Array(1e9)")]
    [InlineData("'x'.repeat(5e8)")]
    [InlineData("const m = new Map(); for (let i = 0; ; i++) m.set(i, { i });")]
    [InlineData("new ArrayBuffer(3e8)")]
    [InlineData("for (;;) { const a = {}, b = { a }; a.b = b; globalThis.last = [globalThis.last, a]; }")]
    [InlineData("let last; for (;;) last = { last };")]
    [InlineData("for (let n = 0; ; n++) globalThis.list = { n, next: globalThis.list, back: () => n };", false)]
    public void Js_Memory_HasALimit_AndTheMachineSurvives(string code, bool after = true)
    {
        using var bench = new Bench();
        ResourceVm vm = bench.Add("big", limits: new ResourceVmLimits(MemoryBytes: 16 << 20, SliceMs: 2000, LoadMs: 4000));
        Assert.False(bench.Run(vm, $"(() => {{ {code} }})()", out string error, "test.js"));
        Assert.NotEmpty(error);
        Assert.True(vm.Stats().PeakMemoryBytes <= 33 << 20, vm.Stats().PeakMemoryBytes.ToString());
        bool alive = bench.Run(vm, "globalThis.last = null; console.log('alive')", out error, "again.js");
        if (!after) return;  // all of it is still in use
        Assert.True(alive, error);
        Assert.Equal("alive", bench.Said);
    }

    /// <summary>The memory ends at any point of the work of the engine, also while it reads the script, and the process goes on.</summary>
    [Theory]
    [InlineData("const a = 'a'.repeat(4e6), b = 'a'.repeat(2e6) + 'b'; a.replaceAll(b, 'c'); a.lastIndexOf(b); a.includes(b); a.split(b);")]
    [InlineData("const o = {}; for (let i = 0; i < 2e4; i++) o[i * 97] = 1;")]
    [InlineData("class A { #p = 1; constructor(x) { this.x = x; } get v() { return this.#p + this.x; } *it() { for (let i = 0; i < 3; i++) yield i; } } class B extends A { constructor() { super(5); this.list = [...super.it()]; } toString() { return `B ${this.v} ${this.list.map((q, i) => q * i).join('|')}`; } } const { a = 1, b: { c, ...rest } = { c: 2, d: 3 } } = {}; label: for (let i = 0; i < 9; i++) { for (let j = 0; j < 9; j++) { switch (j % 4) { case 0: break; case 1: continue label; default: break label; } } } String(new B());")]
    [InlineData("const fs = []; for (let i = 0; i < 40; i++) fs.push(new Function('q', 'return q?.a?.b ?? (q && q.c) + ' + i)); eval('var z = 1; let y = () => z + fs.length; y()'); JSON.parse(JSON.stringify({ fs: fs.map(String), t: 'x y z'.split(' ') }));")]
    public void Js_Memory_MayEndAnywhere(string code)
    {
        // Each of the two machines has the limit for itself: what the one of JavaScript takes when it starts is where to begin.
        ulong lua, js;
        using (var bench = new Bench()) { ResourceVm vm = bench.Add("size"); lua = vm.Stats().MemoryBytes; bench.Run(vm, "1", out _, "test.js"); js = vm.Stats().MemoryBytes - lua; }
        int ended = 0, cut = 0;
        for (ulong more = 0; more < 96 << 10; more += 509)
        {
            using var bench = new Bench();
            ResourceVm vm = bench.Add("full", limits: new ResourceVmLimits(MemoryBytes: js + more, SliceMs: 1000, LoadMs: 1000));
            if (bench.Run(vm, code, out string error, "test.js")) ended++;
            else { Assert.NotEmpty(error); cut++; }
        }
        Assert.True(cut > 0, $"{ended} ended, {lua} and {js} bytes");
    }

    /// <summary>The same with a long script, whose memory or whose time ends while it is read.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Js_ALongScript_IsCutWhileItIsRead(bool memory)
    {
        var text = new StringBuilder("const big = {");
        for (int i = 0; i < 6000; i++) text.Append($"k{i}: [{i}, 'v{i}', {{ a{i}: x => x + {i} }}],");
        text.Append("}; let n = 0; switch (n) {");
        for (int i = 0; i < 3000; i++) text.Append($"case {i}: n += {i}; break;");
        text.Append("} class Z {");
        for (int i = 0; i < 300; i++) text.Append($"m{i}() {{ return this.#p{i}; }} #p{i} = {i};");
        string code = text.Append("}; console.log('done', new Z().m3());").ToString();
        int ended = 0, cut = 0;
        ulong most = 0;
        for (uint i = 1; i <= 50; i++)
        {
            using var bench = new Bench();
            var limits = memory ? new ResourceVmLimits(MemoryBytes: 1_000_000 + i * 250_000UL, SliceMs: 2000, LoadMs: 4000) : new ResourceVmLimits(SliceMs: 2000, LoadMs: i);
            ResourceVm vm;
            try { vm = bench.Add("long", limits: limits); }
            catch (InvalidOperationException) when (!memory) { cut++; continue; }  // in a slow PC one millisecond is not enough for what comes before the script
            if (bench.Run(vm, code, out string error, "test.js")) { ended++; Assert.Contains("done 3", bench.Log); }
            else { cut++; Assert.NotEmpty(error); Assert.DoesNotContain("done 3", bench.Log); }
            if (memory) most = Math.Max(most, vm.Stats().PeakMemoryBytes * 100 / limits.MemoryBytes);
        }
        Assert.True(cut > 0, $"{ended} ended");
        Assert.True(most < 400, $"{most} % of the limit");
    }

    [Theory]
    [InlineData("const f = () => f() + 1; f();")]
    [InlineData("const o = { get x() { return this.x; } }; o.x;")]
    [InlineData("const f = (n) => [1].map(() => f(n + 1)); f(0);")]
    [InlineData("let a = []; for (let i = 0; i < 1e5; i++) a = [a]; JSON.stringify(a);")]
    [InlineData("JSON.parse('['.repeat(1e5))")]
    [InlineData("new RegExp('('.repeat(1e5))")]
    [InlineData("eval('('.repeat(1e5))")]
    [InlineData("exports('me', () => exports.deep.me()); exports.deep.me();")]
    [InlineData("const p = new Proxy({}, { get: (t, k, r) => r[k] }); p.x;")]
    public void Js_TooDeep_IsAnError_NotTheEndOfTheServer(string code)
    {
        using var bench = new Bench();
        ResourceVm vm = bench.Add("deep");
        // With the size of stack that a small thread has.
        string error = "", again = "";
        bool ended = true, alive = false;
        var small = new Thread(() => { ended = bench.Run(vm, code, out error, "test.js"); alive = bench.Run(vm, "console.log('alive')", out again, "again.js"); }, 512 << 10);
        small.Start();
        small.Join();
        Assert.False(ended);
        Assert.NotEmpty(error);
        Assert.True(alive, again);
        Assert.Contains("alive", bench.Log);
    }

    [Fact]
    public void Js_Errors_SayWhere_AndAPromiseThatFailsIsNotLost()
    {
        using var bench = new Bench();
        ResourceVm vm = Js(bench, "err", "on('x', () => {\n  throw new Error('oops');\n});\non('x', () => console.log('the next one runs'));\non('y', async () => {\n  await null;\n  MissingThing();\n});\non('z', () => Promise.reject(new Error('looked after')).catch(() => {}));\non('w', () => { Fail(); });");
        Tell(bench, "x");
        Assert.Contains("event 'x': Error: oops", bench.Log[0]);
        Assert.Contains("test.js:2", bench.Log[0]);
        Assert.Equal("the next one runs", bench.Log[1]);
        bench.Log.Clear();
        Tell(bench, "y");
        bench.Step(1);
        Assert.Contains("MissingThing", Assert.Single(bench.Log));
        Assert.Contains("test.js:7", bench.Said);
        bench.Log.Clear();
        Tell(bench, "z");
        bench.Step(1);
        Assert.Empty(bench.Log);
        Tell(bench, "w");
        Assert.Contains("it failed on purpose", bench.Said);
        Assert.True(vm.Stats().Errors >= 3);
        Assert.False(bench.Run(vm, "let a = ;", out string error, "broken.js"));
        Assert.Contains("broken.js:1", error);
        Assert.False(bench.Run(vm, "const t = {}; t.nothing();", out error, "call.js"));
        Assert.Contains("not a function", error);
    }

    [Fact]
    public void Js_Functions_AreForgotten_WhenNobodyUsesThem()
    {
        using var bench = new Bench();
        ResourceVm js = Js(bench, "giver", "exports('make', (n) => () => n); on('tick', () => {});");
        ResourceVm lua = bench.Add("taker", "local kept = exports.giver:make(7)\nexports('use', function() return kept() end)\nfor i = 1, 50 do exports.giver:make(i) end\nAddEventHandler('again', function() print(kept()) end)");
        Assert.True(js.Stats().Functions >= 51, js.Stats().Functions.ToString());
        // A full cycle of the collector of Lua needs work: the script gives it some.
        Assert.True(bench.Run(lua, "for i = 1, 200000 do local t = { i } end", out string error), error);
        bench.Step(31000); bench.Step(31000);
        Assert.InRange(js.Stats().Functions, 1u, 3u);
        Tell(bench, "again");
        Assert.Contains("7", bench.Log);
        // And the other way round: what JavaScript stops using is told to its owner.
        bench.Add("maker", "exports('make', function(n) return function() return n end end)");
        ResourceVm keeps = Js(bench, "keeps", "globalThis.one = exports.maker.make(1); for (let i = 0; i < 50; i++) exports.maker.make(i); on('one', () => console.log('one is ' + one()));");
        for (int i = 0; i < 30; i++) bench.Step(5000);
        Tell(bench, "one");
        Assert.Contains("one is 1", bench.Log);
        Assert.Equal(0u, keeps.Stats().Functions);
    }

    [Fact]
    public void Js_ManyTimersAndFunctions_HaveALimit_AndTheBudgetIsShared()
    {
        using var bench = new Bench();
        ResourceVm vm = bench.Add("many");
        Assert.False(bench.Run(vm, "for (let i = 0; i < 1e6; i++) setTimeout(() => {}, 1e6);", out string error, "test.js"));
        Assert.Contains("too many timers", error);
        ResourceVm busy = Js(bench, "busy", "globalThis.ran = 0; for (let i = 0; i < 40; i++) setTimeout(() => { const end = Date.now() + 2; while (Date.now() < end); ran++; }, 1); exports('ran', () => ran);");
        bench.Now += 2;
        var watch = Stopwatch.StartNew();
        ulong next = busy.Tick(bench.Now, 5000);
        Assert.True(watch.ElapsedMilliseconds < 60, $"{watch.ElapsedMilliseconds} ms");
        Assert.True(next <= bench.Now);
        for (int i = 0; i < 60 && next <= bench.Now; i++) next = busy.Tick(bench.Now, 5000);
        Assert.Contains("28", Convert.ToHexString(busy.Enter(VmEntry.Export, new MpWriter().Array(3).Text("ran").TextBytes(new MpWriter().Array(0).ToArray()).Int(2).ToArray(), bench.Now, out _)!));
    }

    [Fact]
    public void Js_InTheClient_AnswersItsPage()
    {
        using var bench = new Bench();
        ResourceVm vm = Js(bench, "page", """
            RegisterNuiCallback('buy', (data, cb) => { console.log(data.item, data.n); cb({ ok: true }); cb('twice'); });
            RegisterNuiCallbackType('old'); on('__cfx_nui:old', (data, cb) => cb([data.x]));
            RegisterNuiCallback('later', async (data, cb) => { await Wait(5); cb('late'); });
            """, server: false);
        string Page(string name, string body, long ticket) => Convert.ToHexString(vm.Enter((VmEntry)7, new MpWriter().Array(6).Text(name).Text(name).Text("POST").Map(0).Text(body).Int(ticket).ToArray(), bench.Now, out string error) ?? throw new Exception(error));
        Assert.Equal("91C3", Page("buy", "{\"item\":\"bread\",\"n\":2}", 1));
        Assert.Equal("91C3", Page("old", "{\"x\":5}", 2));
        Assert.Equal("91C3", Page("later", "not json", 3));
        Assert.Equal("91C2", Page("nobody", "{}", 4));
        bench.Step(10);
        Assert.Equal(new[] { "bread 2", "page 1 200 {\"ok\":true}", "page 2 200 [5]", "page 3 200 \"late\"" }, bench.Log);
    }
}
