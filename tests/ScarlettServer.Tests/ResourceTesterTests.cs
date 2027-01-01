using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Import;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Testing;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>/resource test: what it has to find in a resource, and what it must not touch.</summary>
public sealed class ResourceTesterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "scarlett-tester-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private string Make(string name, string manifest, params (string File, string Code)[] files)
    {
        string at = Path.Combine(_root, name);
        foreach ((string file, string code) in files.Prepend(("fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nscarlett_dialect 'fivem'\n" + manifest)))
        {
            string path = Path.Combine(at, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, code);
        }
        return at;
    }

    private static string Text(ResourceTestReport r) => string.Join("\n", ResourceTest.Lines(r).Select(l => l.Text));

    private const string Shop = """
        local stock = { bread = 2 }
        RegisterCommand('shop', function(source, args)
            if not stock[args[1]] or stock[args[1]] == 0 then TriggerClientEvent('shop:answer', source, 'none', 0) return end
            stock[args[1]] = stock[args[1]] - 1
            TriggerClientEvent('shop:answer', source, args[1], stock[args[1]])
        end, false)
        RegisterNetEvent('shop:fill', function(what, many)
            if not IsPlayerAceAllowed(source, 'command.fill') then return end
            stock[what] = many
            TriggerClientEvent('shop:filled', -1, { what = what, many = many })
        end)
        RegisterNetEvent('shop:where', function()
            local ped = GetPlayerPed(source)
            TriggerClientEvent('shop:here', source, GetEntityCoords(ped), GetVehiclePedIsIn(ped, false) ~= 0)
        end)
        RegisterNetEvent('shop:later', function() local who = source SetTimeout(3600000, function() TriggerClientEvent('shop:late', who) end) end)
        AddEventHandler('playerConnecting', function(name, refuse) if name == 'Bad' then refuse('not today') CancelEvent() end end)
        """;

    [Fact]
    public async Task ItsTests_RunWithPlayersThatDoNotExist()
    {
        string at = Make("shop", "server_script 'server.lua'\nclient_script 'client.lua'\nscarlett_test 'tests/*.lua'", ("server.lua", Shop), ("client.lua", "RegisterNetEvent('shop:answer', function() end)"),
            ("tests/buy.lua", """
                test('it sells until there is none', function(player)
                    player:says('/shop bread')
                    equal({ player:hears('shop:answer') }, { 'bread', 1 })
                    player:says('/shop bread')
                    player:says('/shop bread')
                    equal(select(2, player:hears('shop:answer')), 0)
                    equal(player:hears('shop:answer'), 'none')
                end)
                test('only who may do it fills it, and everybody knows', function(player)
                    player:emits('shop:fill', 'milk', 5)
                    player:hearsNothing('shop:filled')
                    local boss = join('Eva', 'admin')
                    boss:emits('shop:fill', 'milk', 5)
                    equal(player:hears('shop:filled'), { what = 'milk', many = 5 })
                    boss:leaves()
                end)
                test('where they are', function(player)
                    player:goes(100.0, 200.0, 30.0)
                    player:emits('shop:where')
                    local place, inside = player:hears('shop:here')
                    equal(math.floor(place.x + 0.5), 100)
                    equal(inside, false)
                    local car = CreateVehicle(0x1234567812345678, 1.0, 2.0, 3.0, 90.0, true, true)
                    player:sits(car)
                    player:emits('shop:where')
                    local _, now = player:hears('shop:here')
                    equal(now, true)
                end)
                test('an hour later', function(player)
                    player:emits('shop:later')
                    player:hearsNothing('shop:late')
                    skip(3600000)
                    player:hears('shop:late')
                end)
                test('who is not let in', function()
                    local ok, why = pcall(join, 'Bad')
                    equal(ok, false)
                    equal(why:find('not today', 1, true) ~= nil, true)
                end)
                """),
            ("tests/wrong.lua", "test('this one is wrong', function(player) player:hears('nothing:at-all', 200) end)\ntest('and this', function() equal({ 1 }, { 2 }, 'the list') end)"));
        ResourceTestReport r = await ResourceTest.RunFolderAsync(at);
        Assert.Empty(r.Faults);
        Assert.Equal(7, r.Cases.Count);
        Assert.True(r.Cases.Take(5).All(c => c.Ok), Text(r));
        Assert.False(r.Ok);
        Assert.Contains("wrong.lua:1: Ana did not hear 'nothing:at-all'", r.Cases[5].Why);
        Assert.Contains("wrong.lua:2: the list: [2] was expected, and it is [1]", r.Cases[6].Why);
    }

    [Fact]
    public async Task WithoutTests_ItSaysWhatIsWrong_OnEachSide()
    {
        string at = Make("bad", "server_scripts { 'server.lua', 'gone.lua' }\nclient_scripts { 'client.lua', 'more.lua' }",
            ("server.lua", "AddEventHandler('playerJoining', function() local t = nil; t.x = 1 end)\nRegisterCommand('a', function()\n  GetThisDoesNotExist(1)\nend, false)"),
            ("client.lua", "local a = 1\nif a then\nprint('open'"), ("more.lua", "CreateThread(function() error('the client never runs here') end)"));
        ResourceTestReport r = await ResourceTest.RunFolderAsync(at);
        string all = Text(r);
        Assert.False(r.Ok);
        Assert.Contains(r.Faults, f => f.Contains("bad/server.lua:3") && f.Contains("GetThisDoesNotExist"));
        Assert.Contains(r.Faults, f => f.Contains("gone.lua"));
        Assert.Contains(r.Faults, f => f.Contains("client.lua:3"));
        Assert.Contains(r.Faults, f => f.Contains("server.lua:1") && f.Contains("nil value"));
        Assert.DoesNotContain("never runs here", all);
    }

    [Fact]
    public async Task ATestThatNeverEnds_IsCut()
    {
        string at = Make("slow", "server_script 'server.lua'\nscarlett_test 'test.lua'", ("server.lua", "print('here')"), ("test.lua", "test('for ever', function() while true do Wait(50) end end)"));
        ResourceTestReport r = await ResourceTest.RunFolderAsync(at, TimeSpan.FromSeconds(2));
        Assert.Contains(r.Faults, f => f.Contains("for ever"));
    }

    [Fact]
    public async Task WhatItNeeds_ComesWithIt_AndNothingOfTheirsIsWritten()
    {
        Make("bank", "server_script 'bank.lua'", ("bank.lua", "exports('rate', function() return 7 end)"));
        string at = Make("loans", "dependency 'bank'\nshared_script '@scarlett/lib.lua'\nserver_script 'server.lua'\nscarlett_test 'test.lua'",
            ("server.lua", "assert(Scarlett.t('without.texts').en == 'without.texts')\nSetResourceKvp('a', 'b')\nSaveResourceFile(GetCurrentResourceName(), 'note.txt', 'x', -1)\nRegisterCommand('rate', function(source) TriggerClientEvent('loans:rate', source, exports.bank:rate(), ScarlettIsPlayerSafe(source)) end, false)"),
            ("test.lua", "test('the rate', function(player) player:says('rate') equal({ player:hears('loans:rate') }, { 7, false }) equal(LoadResourceFile('loans', 'note.txt'), 'x') end)"));
        ResourceTestReport r = await ResourceTest.RunFolderAsync(at);
        Assert.True(r.Ok && r.Cases.Count == 1, Text(r));
        Assert.False(File.Exists(Path.Combine(at, "note.txt")));

        Make("alone", "dependency 'nowhere'\nserver_script 'server.lua'", ("server.lua", "print('here')"));
        Assert.Contains((await ResourceTest.RunFolderAsync(Path.Combine(_root, "alone"))).Faults, f => f.Contains("nowhere"));
    }

    [Theory]
    [InlineData("empty", false, 1)]
    [InlineData("empty", true, 1)]
    [InlineData("page", false, 2)]
    [InlineData("page", true, 2)]
    [InlineData("phone", false, 0)]
    public async Task WhatResourceNewMakes_PassesItsOwnTests(string kind, bool js, int tests)
    {
        string at = Path.Combine(_root, "taxi");
        foreach ((string file, byte[] content) in ResourceTemplates.Files(kind, "taxi", js))
        {
            string path = Path.Combine(at, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
        }
        ResourceTestReport r = await ResourceTest.RunFolderAsync(at);
        Assert.True(r.Ok, Text(r));
        Assert.Empty(r.Notices);
        Assert.Equal(tests, r.Cases.Count);
    }

    [Fact]
    public async Task TheOrder_AnswersInTheConsole_AndThePlayersNoticeNothing()
    {
        var log = new List<string>();
        string All() { lock (log) return string.Join("\n", log); }
        await using var srv = new UdpTestServer(c => c.BaseResources = "off", host => host.Log += line => { lock (log) log.Add(line); });
        Assert.True(ConsoleCommandProcessor.TryExecute("/resource new empty first", srv.Host, srv.Config));
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Eva");
        Assert.True(ConsoleCommandProcessor.TryExecute("/resource test first", srv.Host, srv.Config));
        await a.Until(() => All().Contains(I18n.F("str.rtest.ok", "first", 1)), "no answer: " + All(), 20_000);
        Assert.DoesNotContain("Ana", string.Join(" ", srv.Host.GetOnlineSessions().Select(s => s.ToString())));
        Assert.True(ConsoleCommandProcessor.TryExecute("/resource test nothing", srv.Host, srv.Config));
        Assert.Contains(I18n.F("str.rtest.unknown", "nothing"), All());
    }

    [Fact]
    public void TheFunctionsOfScarlett_AreNotMissing()
    {
        Assert.Contains("ScarlettIsPlayerSafe", OfferedFunctions.Of(client: false));
        Assert.DoesNotContain("ScarlettTest", OfferedFunctions.Of(client: false));
    }
}
