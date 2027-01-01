using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What a library made of several files expects from the engine: modules, where a function comes from, texts and shapes.</summary>
public sealed partial class ResourceVmTests
{
    private static List<string> Lines(string code, bool server = true)
    {
        using var bench = new Bench();
        bench.Add("a", code, server: server);
        bench.Step(10);
        return bench.Log;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Modules_BringTheTextsOfTheLuaOfFiveM(bool server) => Assert.Equal([
        "2\ta\tb.c", "4\t1\t2\t3\t", "1\tnone", "2\th\té", "x y|x y|", "1,nil,true", "true\ttrue\ttrue", "true\tnil"], Lines("""
            local function all(...) print(select('#', ...), ...) end
            all(string.strsplit('.', 'a.b.c', 2))
            all(string.strsplit('-]', '1-2]3-'))
            all(string.strsplit(':', 'none'))
            all(string.strsplit('', 'hé'))
            print((' x y \n'):strtrim() .. '|' .. string.strtrim('--x y-', '-') .. '|' .. string.strtrim('   '))
            print(string.strjoin(',', 1, nil, true))
            local t = os.nanotime()
            print(t > 0, os.microtime() >= t // 1000, os.deltatime(t) >= 0)
            print(msgpack.sentinel() == msgpack.sentinel(), (msgpack.setoption('ignore_invalid', true)))
            """, server));

    [Fact]
    public void AThread_IsToldItsNumber_BeforeTheOneThatMadeItKnowsIt()
    {
        Assert.Equal(["true", "1", "true", "true\ttrue"], Lines("""
            local seen
            local id = Citizen.CreateThreadNow(function(me, ...) seen = me print(select('#', ...) == 0) Wait(0) end)
            print(id == seen and 1)
            local later later = CreateThread(function(me) print(me == later) end)
            local timer timer = SetTimeout(1, function(me) print(me == timer, Citizen.InvokeNative(`FORMAT_STACK_TRACE` & 0xFFFFFFFF, nil, 0, Citizen.ResultAsString()):find('stack') ~= nil) end)
            """));
    }

    [Fact]
    public void Modules_KnowWhichFunctionIsRunning_ButNotTheOnesOfTheEngine()
    {
        // A class that keeps a field for its own functions looks for them in the levels above.
        Assert.Equal(["true\tfalse", "function\tfalse", "nil"], Lines("""
            local mine = {}
            local function inside(level) while true do local i = debug.getinfo(level, 'f') if not i then return false end if mine[i.func] then return true end level = level + 1 end end
            local function method() local ok, r = pcall(function() return inside(1) end) return r end
            mine[method] = true
            print(method(), inside(1))
            print(type(debug.getinfo(CreateThread, 'f').func), debug.getinfo(CreateThread, 'f').func == CreateThread)
            print(debug.getinfo(99, 'f'))
            """));
    }

    [Fact]
    public void Modules_HaveShapes_ThatTurnAndMove()
    {
        Assert.Equal(["4\ttrue\ttrue\ttrue", "true\tfalse\tfalse\ttrue\tfalse", "true\tfalse", "10\t20\t5", "false\ttrue", "false", "false", "255\t3"], Lines("""
            local glm = require 'glm'
            local box = glm.polygon.new({ vec3(2, 1, 0), vec3(-2, 1, 0), vec3(-2, -1, 0), vec3(2, -1, 0) })
            print(#box, box:isPlanar(), box:isConvex(), box:isSimple())
            local at = quat(90.0, vec3(0, 0, 1)) * box + vec3(10, 20, 5)
            -- Turned: now it is long in y. Its quarter of thickness is 1, two up and two down.
            print(at:contains(vec3(10, 21.5, 6.9), 1), at:contains(vec3(10, 21.5, 7.1), 1), at:contains(vec3(11.5, 20, 5), 1), glm.polygon.contains(at, vec3(10.9, 20, 5), 1), at:contains(vec3(10, 22.1, 5), 1))
            -- A wall that stands.
            local wall = glm.polygon.new({ vec3(0, 0, 0), vec3(4, 0, 0), vec3(4, 0, 3), vec3(0, 0, 3) })
            print(wall:contains(vec3(2, 0.1, 1), 0.1), wall:contains(vec3(2, 0.1, 4), 0.1))
            local c = at:centroid()
            print(math.floor(c.x + 0.5), math.floor(c.y + 0.5), math.floor(c.z + 0.5))
            local arrow = glm.polygon.new({ vec3(0, 0, 0), vec3(4, 0, 0), vec3(1, 1, 0), vec3(0, 4, 0) })
            print(arrow:isConvex(), arrow:isSimple())
            print(glm.polygon.new({ vec3(0, 0, 0), vec3(2, 2, 0), vec3(2, 0, 0), vec3(0, 2, 0) }):isSimple())
            print(glm.polygon.new({ vec3(0, 0, 0), vec3(4, 0, 0), vec3(4, 4, 1), vec3(0, 4, 0) }):isPlanar())
            print(glm.tointeger(255.0), glm.tointeger(3.7))
            """));
    }
}
