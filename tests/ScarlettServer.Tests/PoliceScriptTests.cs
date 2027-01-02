using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The stars that the police of the game gives, for the resources of the server.</summary>
public sealed class PoliceScriptTests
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

    [Fact]
    public async Task TheStarsAndTheArrestAreTold_AndNobodyInventsAnArrest()
    {
        await using UdpTestServer srv = Open("""
            AddEventHandler('scarlett:starsChanged', function(player, now, before) print('stars', player, now, before, GetPlayerWantedLevel(player)) end)
            AddEventHandler('scarlett:playerArrested', function(player, stars) print('arrested', player, stars) end)
            RegisterNetEvent('scarlett:arrested', function() print('leaked') end)
            AddEventHandler('playerDropped', function() print('gone with', GetPlayerWantedLevel(source)) end)
            """);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        byte stars = 0;
        uint sequence = 0;
        c.Extra = () => [(Movement("p", ++sequence, 0, stars: stars), false)];
        c.Emit("scarlett:arrested", new MpWriter().Array(1).Int(5));
        await c.Quiet(400);
        Assert.False(Said("arrested"), All());

        stars = 6;
        await c.Until(() => Said($"stars\t{c.Number}\t6\t0\t6"), "the stars were not told\n" + All());
        stars = 0;
        await c.Until(() => Said($"stars\t{c.Number}\t0\t6\t0"), "that they went away was not told");
        c.Emit("scarlett:arrested", new MpWriter().Array(1).Int(1));
        c.Emit("scarlett:arrested", new MpWriter().Array(1).Int(1));
        await c.Until(() => Said($"arrested\t{c.Number}\t6"), "the arrest was not told");
        await c.Quiet(300);
        lock (_log) Assert.Single(_log, l => l.Contains("arrested\t"));
        Assert.False(Said("leaked"), All());
    }

    /// <summary>The game arrests somebody again and again until its agents are gone. What they pay for some stars they pay once.</summary>
    [Fact]
    public async Task TheSameStarsAreArrestedOnce_AndNewOnesAgain()
    {
        await using UdpTestServer srv = Open("""
            AddEventHandler('scarlett:starsChanged', function(player, now) print('stars', now) end)
            AddEventHandler('scarlett:playerArrested', function(player, stars) print('arrested', player, stars) end)
            RegisterNetEvent('mark', function(n) print('mark', n, 'heard') end)
            """);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        byte stars = 0;
        uint sequence = 0;
        int marks = 0;
        c.Extra = () => [(Movement("p", ++sequence, 0, stars: stars), false)];
        int Times() { lock (_log) return _log.Count(l => l.Contains("arrested\t")); }
        // What is sent goes in order: once the mark is heard, the arrest before it was looked at, however slow the machine is.
        async Task Arrest()
        {
            string mark = $"mark\t{++marks}\theard";
            c.Emit("scarlett:arrested", new MpWriter().Array(1).Int(2));
            c.Emit("mark", new MpWriter().Array(1).Int(marks));
            await c.Until(() => Said(mark), "the arrest was not looked at", 15000);
        }
        async Task Have(byte many) { stars = many; await c.Until(() => Said($"stars\t{many}"), $"{many} stars were not seen", 15000); }
        await Have(2);
        await Arrest();
        Assert.Equal(1, Times());
        await c.Quiet(2100);  // the same stars are still there
        await Arrest();
        Assert.Equal(1, Times());
        await Have(0);
        await Arrest();
        Assert.Equal(1, Times());
        await Have(1);
        await Arrest();
        Assert.Equal(2, Times());
    }

    [Fact]
    public async Task AResourceSaysHowManyThereMayBe_AndNothingStaysWithoutIt()
    {
        await using UdpTestServer srv = Open("""
            RegisterCommand('rules', function()
                print('rules', ScarlettSetMaxStars(-1, 4), ScarlettSetMaxStars(GetPlayers()[1], 9), ScarlettSetMaxStars(999, 1))
                area = ScarlettAddPoliceArea(100.0, 200.0, 30.0, 50.0)
                other = ScarlettAddPoliceArea(vector3(1.0, 2.0, 3.0), 10.0, 2)
                print('areas', area > 0, other > area, ScarlettAddPoliceArea(0.0, 0.0, 0.0, -1.0))
                print('state', GlobalState['scarlett:maxStars'], Player(GetPlayers()[1]).state['scarlett:maxStars'], #GlobalState['scarlett:policeAreas'], GlobalState['scarlett:policeAreas'][1][4], GlobalState['scarlett:policeAreas'][2][5])
                SetPlayerWantedLevel(GetPlayers()[1], 3, false)
                ClearPlayerWantedLevel(GetPlayers()[1])
            end)
            RegisterCommand('less', function() print('less', ScarlettRemovePoliceArea(area), ScarlettRemovePoliceArea(area), #GlobalState['scarlett:policeAreas'], ScarlettSetMaxStars(-1), GlobalState['scarlett:maxStars'], Player(GetPlayers()[1]).state['scarlett:maxStars']) end)
            """);
        bool Run(string line) => ScarlettServer.Services.ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        Run("/rules");
        await c.Until(() => Said("rules\ttrue\ttrue\tfalse") && Said("areas\ttrue\ttrue\t0") && Said("state\t4\t6\t2\t50.0\t2"), "the rules were not put\n" + All());
        string[] orders = ["94b4536574506c6179657257616e7465644c6576656c" + c.Number.ToString("x2") + "03c2", "94b4536574506c6179657257616e7465644c6576656c" + c.Number.ToString("x2") + "00c2"];
        await c.Until(() => orders.All(o => c.Got.Any(m => m.Kind == ScriptMessageKind.Event && m.Name == ScriptWorld.OrderEvent && ScriptClient.Show(m.Data) == o)), "its game was not asked");
        // Its player does not change what was decided about it.
        c.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, ScriptWorld.PlayerBag + c.Number, ScriptWorld.MaxStarsKey) { Data = new MpWriter().Int(1).ToArray() });
        await c.Quiet(200);
        Run("/less");
        await c.Until(() => Said("less\ttrue\tfalse\t1\ttrue\tnil\t6"), "they were not taken away\n" + All());
        srv.Host.SetResourceRunning("a", false);
        await c.Until(() => c.State(ScriptWorld.GlobalBag, ScriptWorld.PoliceAreasKey) == "c0" && c.State(ScriptWorld.PlayerBag + c.Number, ScriptWorld.MaxStarsKey) == "c0", "a rule stays without its resource");
    }
}
