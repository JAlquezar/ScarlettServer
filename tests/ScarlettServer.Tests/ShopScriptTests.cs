using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The shops of the game, for the resources of the server: closed, with other prices, and what is eaten.</summary>
public sealed class ShopScriptTests
{
    private readonly List<string> _log = [];
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private string All() { lock (_log) return string.Join("\n", _log); }

    private UdpTestServer Open(params string[] scripts) => new(c => { }, host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        for (int i = 0; i < scripts.Length; i++)
        {
            string dir = Path.Combine(host.Resources.DirectoryPath, ((char)('a' + i)).ToString());
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
            File.WriteAllText(Path.Combine(dir, "s.lua"), scripts[i]);
        }
    });

    [Fact]
    public async Task ResourcesCloseTheShopsAndSetPrices_AndNothingStaysWithoutThem()
    {
        await using UdpTestServer srv = Open("""
            RegisterCommand('shut', function()
                print('shut', ScarlettCloseGameShops(-1, true), ScarlettCloseGameShops(GetPlayers()[1]), ScarlettCloseGameShops(999, true))
                print('prices', ScarlettSetShopPrice('1a2b3c4d', 150), ScarlettSetShopPrice(10000000, 0), ScarlettSetShopPrice('hat', 2.9), ScarlettSetShopPrice('hat', -1), ScarlettSetShopPrice('hat', 0/0))
            end)
            RegisterCommand('open', function() print('open', ScarlettCloseGameShops(-1, false), ScarlettSetShopPrice('1A2B3C4D')) end)
            """, "RegisterCommand('other', function() print('other', ScarlettCloseGameShops(-1, true), ScarlettSetShopPrice('1a2b3c4d', 1)) end)");
        void Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        string mine = ScriptWorld.PlayerBag + c.Number;
        string? Closed(string bag) => c.State(bag, ScriptWorld.ShopsClosedKey);
        string? Prices() => c.State(ScriptWorld.GlobalBag, ScriptWorld.ShopPricesKey);
        Run("/shut");
        await c.Until(() => Said("shut\ttrue\ttrue\tfalse") && Said("prices\ttrue\ttrue\ttrue\tfalse\tfalse"), "they were not put\n" + All());
        // In order of their number: 10000000 is a number and not eight digits.
        (uint Item, long Dollars)[] things = [(10000000, 0), (0x1A2B3C4D, 150), (ScriptWorld.HashOfName("hat"), 2)];
        static string Table((uint Item, long Dollars)[] all)
        {
            MpWriter w = new MpWriter().Array(all.Length * 2);
            foreach ((uint item, long dollars) in all) w.Int(item).Int(dollars);
            return ScriptClient.Show(w.ToArray());
        }
        await c.Until(() => Closed(ScriptWorld.GlobalBag) == "c3" && Closed(mine) == "c3" && Prices() == Table(things), "the game was not told: " + Prices());
        c.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, mine, ScriptWorld.ShopsClosedKey) { Data = new MpWriter().Bool(false).ToArray() });
        await c.Quiet(200);
        Assert.Equal("c3", Closed(mine));

        Run("/other");
        await c.Until(() => Said("other\ttrue\tfalse"), "the price is of the first one that put it\n" + All());
        Run("/open");
        await c.Until(() => Said("open\ttrue\ttrue") && Prices() == Table([things[0], things[2]]), "it was not taken away");
        Assert.Equal("c3", Closed(ScriptWorld.GlobalBag));  // the other one still wants them closed
        srv.Host.SetResourceRunning("b", false);
        await c.Until(() => Closed(ScriptWorld.GlobalBag) == "c0", "they stay closed without the resource");
        srv.Host.SetResourceRunning("a", false);
        await c.Until(() => Closed(mine) == "c0" && Prices() == "c0", "something stays without its resource");
    }

    [Fact]
    public async Task TheSystemsOfTheStory_GoOffForOneOrForAll_AndComeBack()
    {
        await using UdpTestServer srv = Open("RegisterCommand('off', function() local p = GetPlayers()[1] print('off', ScarlettSetWorldSystem(-1, 'ATMs', false), ScarlettSetWorldSystem(p, 'PlayerVehicles', false), ScarlettSetWorldSystem(p, '1c7a8485', true), ScarlettSetWorldSystem(999, 'ATMs', false), ScarlettSetWorldSystem(-1)) end) " +
            "RegisterCommand('back', function() print('back', ScarlettSetWorldSystem(-1, 'ATMs')) end)",
            "RegisterCommand('on', function() print('on', ScarlettSetWorldSystem(-1, 'ATMs', true), ScarlettSetWorldSystem(-1, 'Rentals', true)) end)");
        void Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        string mine = ScriptWorld.PlayerBag + c.Number;
        const uint machines = 0x1C7A8485, hired = 0x2C71251F, cars = 0xC7C927AF;  // as the game has them
        static string Table(params (uint System, bool On)[] all)
        {
            MpWriter w = new MpWriter().Array(all.Length * 2);
            foreach ((uint system, bool on) in all) w.Int(system).Bool(on);
            return ScriptClient.Show(w.ToArray());
        }
        Run("/off");
        await c.Until(() => Said("off\ttrue\ttrue\ttrue\tfalse\tfalse") && c.State(ScriptWorld.GlobalBag, ScriptWorld.WorldSystemsKey) == Table((machines, false)) && c.State(mine, ScriptWorld.WorldSystemsKey) == Table((machines, true), (cars, false)), "they were not put\n" + All());
        Run("/on");
        await c.Until(() => Said("on\ttrue\ttrue") && c.State(ScriptWorld.GlobalBag, ScriptWorld.WorldSystemsKey) == Table((machines, false), (hired, true)), "off does not win over on");
        Run("/back");
        await c.Until(() => c.State(ScriptWorld.GlobalBag, ScriptWorld.WorldSystemsKey) == Table((machines, true), (hired, true)), "it was not taken away");
        srv.Host.SetResourceRunning("a", false);
        srv.Host.SetResourceRunning("b", false);
        await c.Until(() => c.State(ScriptWorld.GlobalBag, ScriptWorld.WorldSystemsKey) == "c0" && c.State(mine, ScriptWorld.WorldSystemsKey) == "c0", "a rule stays without its resource");
    }

    [Fact]
    public async Task EachBiteIsTold_AndOnlyWhatMakesSense()
    {
        await using UdpTestServer srv = Open("""
            RegisterNetEvent('scarlett:itemConsumed')
            AddEventHandler('scarlett:itemConsumed', function(player, kind, item) print('ate', player, kind, item, source) end)
            """);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        void Eat(string kind, string item) => c.Emit(ScriptWorld.ConsumedEvent, new MpWriter().Array(2).Text(kind).Text(item));
        Eat("money", "000000ab");
        Eat("food", "AB");
        c.Emit(ScriptWorld.ConsumedEvent, new MpWriter().Array(1).Int(5));
        Eat("food", "000000ab");
        Eat("food", "000000ab");  // at once: nobody eats so fast
        await c.Until(() => Said($"ate\t{c.Number}\tfood\t000000ab"), "nobody was told\n" + All());
        await c.Quiet(500);
        Eat("drink", "00000002");
        await c.Until(() => Said($"ate\t{c.Number}\tdrink\t00000002"), "the second one was not told\n" + All());
        lock (_log) Assert.Equal(2, _log.Count(l => l.Contains("ate\t")));
    }
}
