using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The doors of the buildings: the ones that a resource locks, and the ones that the players have open.</summary>
public sealed class DoorScriptTests
{
    private readonly List<string> _log = [];
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private string All() { lock (_log) return string.Join("\n", _log); }

    private UdpTestServer Open(string script) => new(c => { }, host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        string dir = Path.Combine(host.Resources.DirectoryPath, "a");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
        File.WriteAllText(Path.Combine(dir, "s.lua"), script);
    });

    private static string Rules(params (double X, double Y, double Z, double Metres, bool Locked)[] all)
    {
        MpWriter w = new MpWriter().Array(all.Length);
        foreach (var r in all) w.Array(5).Number(r.X).Number(r.Y).Number(r.Z).Number(r.Metres).Bool(r.Locked);
        return ScriptClient.Show(w.ToArray());
    }
    private static string Doors(params (long Id, int By, int Ratio, bool Forced)[] all)
    {
        MpWriter w = new MpWriter().Array(all.Length * 4);
        foreach (var d in all) w.Int(d.Id).Int(d.By).Int(d.Ratio).Bool(d.Forced);
        return ScriptClient.Show(w.ToArray());
    }
    private static MpWriter Moved(long id, double x, double ratio, bool forced = false) => new MpWriter().Array(6).Int(id).Number(x).Number(0).Number(0).Number(ratio).Bool(forced);

    [Fact]
    public async Task AStationIsLocked_ButNotForItsPolice_AndItOpensWithoutTheResource()
    {
        await using UdpTestServer srv = Open("""
            RegisterCommand('lock', function()
                local p = GetPlayers()[1]
                print('lock', ScarlettLockDoors(-1, 100.0, 200.0, 30.0, 25.0, true), ScarlettLockDoors(p, vector3(100.0, 200.0, 30.0), 25.0, false), ScarlettLockDoors(999, 1.0, 1.0, 1.0, 5.0, true), ScarlettLockDoors(-1, 1.0, 1.0, 1.0, 900.0, true))
            end)
            RegisterCommand('less', function() print('less', ScarlettLockDoors(GetPlayers()[1], 100.0, 200.0, 30.0, 25.0)) end)
            """);
        void Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        string mine = ScriptWorld.PlayerBag + c.Number;
        Run("/lock");
        await c.Until(() => Said("lock\ttrue\ttrue\tfalse\tfalse") && c.State(ScriptWorld.GlobalBag, ScriptWorld.DoorRulesKey) == Rules((100, 200, 30, 25, true)) && c.State(mine, ScriptWorld.DoorRulesKey) == Rules((100, 200, 30, 25, false)), "they were not locked\n" + All());
        Run("/less");
        await c.Until(() => c.State(mine, ScriptWorld.DoorRulesKey) == "c0", "the key was not taken away");
        srv.Host.SetResourceRunning("a", false);
        await c.Until(() => c.State(ScriptWorld.GlobalBag, ScriptWorld.DoorRulesKey) == "c0", "they stay locked without the resource");
    }

    [Fact]
    public async Task ADoorThatAPlayerOpens_IsOpenForAll_AndNobodyOpensAFarOrALockedOne()
    {
        await using UdpTestServer srv = Open("""
            AddEventHandler('scarlett:doorForced', function(player, x, y, z) print('forced', player, x) end)
            RegisterNetEvent('scarlett:doorMoved', function() print('leaked') end)
            ScarlettLockDoors(-1, 105.0, 0.0, 0.0, 1.0, true)
            RegisterCommand('away', function() SetPlayerRoutingBucket(GetPlayers()[1], 7) end)
            """);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        uint sequence = 0;
        c.Extra = () => [(Movement("p", ++sequence, 100), false)];
        string? Shared(int bucket = 0) => c.State(ScriptWorld.GlobalBag, ScriptWorld.OpenDoorsKey + (bucket == 0 ? "" : ":" + bucket));
        await c.Quiet(200);
        c.Emit(ScriptWorld.DoorMovedEvent, Moved(11, 500, 1));       // far
        c.Emit(ScriptWorld.DoorMovedEvent, Moved(12, 105, 1));       // locked
        c.Emit(ScriptWorld.DoorMovedEvent, Moved(13, 101, 3));       // more than open
        c.Emit(ScriptWorld.DoorMovedEvent, Moved(-14, 101, -0.8));
        await c.Until(() => Shared() == Doors((-14, c.Number, -80, false)), "it was not shared, or another one was: " + Shared() + "\n" + All());
        c.Emit(ScriptWorld.DoorMovedEvent, Moved(-14, 101, 0));
        await c.Until(() => Shared() == "c0", "it was not shut");
        c.Emit(ScriptWorld.DoorMovedEvent, Moved(15, 102, 1, forced: true));
        await c.Until(() => Said($"forced\t{c.Number}\t102.0") && Shared() == Doors((15, c.Number, 100, true)), "the one that was broken was not told\n" + All());
        ConsoleCommandProcessor.TryExecute("/away", srv.Host, srv.Config);
        await c.Until(() => c.State(ScriptWorld.PlayerBag + c.Number, ScriptWorld.BucketKey) == "07" && Shared() == "c0", "a broken one stays open with nobody around");
        c.Emit(ScriptWorld.DoorMovedEvent, Moved(16, 102, 1));
        await c.Until(() => Shared(7) == Doors((16, c.Number, 100, false)) && Shared() == "c0", "each dimension does not have its own");
        await c.Until(() => Shared(7) == "c0", "one that nobody says any more stays open", 12000);
        Assert.False(Said("leaked"), All());
    }
}
