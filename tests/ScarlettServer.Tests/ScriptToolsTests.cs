using System.Text.RegularExpressions;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What the server lets a resource do with the world, with the pace of its events, with what only one player may know, and with its texts.</summary>
public sealed class ScriptToolsTests
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'\n";

    [Fact]
    public async Task TheWorld_IsChangedByWhoMay_AndTheOwnersSettingsStayAsTheyWere()
    {
        await using var s = new CoreBench("", c => { c.Weather = "clear"; c.GameHour = 9; c.TrafficDensity = 1; },
            ("server.cfg", "add_ace resource.storm command.weather allow\nadd_ace resource.storm command.time allow\nadd_ace resource.storm command.traffic allow\nadd_ace resource.storm command.cops allow\nstart storm\nstart nobody\n"),
            ("storm/fxmanifest.lua", Manifest), ("storm/s.lua", """
                print('did', SetServerWeather('thunder'), SetServerWeather('soup'), SetServerTime(22, 30), SetServerTraffic(0.25), SetServerCops(false), SetServerPeds(0))
                local w = GetServerWorld()
                print('world', w.hour, w.minute, w.weather, w.traffic, w.cops, w.peds > 0)
                """),
            ("nobody/fxmanifest.lua", Manifest), ("nobody/s.lua", "print('nobody', SetServerWeather('rain'))"));
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("world\t")) && s.Log.Any(l => l.Contains("nobody\t"))), string.Join("\n", s.Log));
        Assert.Contains(s.Log, l => l.Contains("did\ttrue\tfalse\ttrue\ttrue\ttrue\tfalse"));
        Assert.Contains(s.Log, l => l.Contains("world\t22\t30\tthunder\t0.25\tfalse\ttrue"));
        Assert.Contains(s.Log, l => l.Contains("nobody\tfalse"));
        var now = s.Server.Host.WorldSync.GetSnapshot();
        Assert.Equal(("thunder", 22), (now.Weather, now.GameHour));
        Assert.Equal(("clear", 9, 1.0), (s.Server.Config.Weather, s.Server.Config.GameHour, s.Server.Config.TrafficDensity));
    }

    /// <summary>The memory is cleaned in the middle of the loops: a key that was just taken out is still the place from where the loop goes on.</summary>
    [Fact]
    public async Task AList_CanBeEmptiedWhileItIsReadThrough()
    {
        await using var s = new CoreBench("", null, ("empty/fxmanifest.lua", Manifest), ("empty/s.lua", """
            lists, other = {}, {}
            for i = 1, 20000 do other[i] = { i } end
            for n = 1, 20 do
                lists[n] = {}
                for i = 1, 300 do lists[n][('key %d of %d'):format(i, n)] = { i } end
            end
            CreateThread(function()
                local seen = 0
                local ok, why = pcall(function()
                    for n = 1, #lists do
                        for name in pairs(lists[n]) do
                            lists[n][name] = nil
                            seen = seen + 1
                            local waste = {}
                            for i = 1, 40 do waste[i] = { i } end
                        end
                        Wait(0)
                    end
                end)
                print('emptied', ok, seen, #other, why)
            end)
            """));
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("emptied\t"))), string.Join("\n", s.Log));
        Assert.Contains(s.Log, l => l.Contains("emptied\ttrue\t6000\t20000"));
    }

    [Fact]
    public async Task AnEvent_HasThePaceThatItsResourceSays_AndGoesBackWhenItStops()
    {
        await using var s = new CoreBench("", null, ("slow/fxmanifest.lua", Manifest), ("slow/s.lua", """
            local n = 0
            SetNetEventLimit('slow:rob', 0.2, 2, 64)
            RegisterNetEvent('slow:rob', function(what) n = n + 1 print('robbed', n, #tostring(what)) end)
            print('bad', pcall(SetNetEventLimit, 'x', 0))
            """));
        CoreBench.Person a = await s.EnterAsync("a", "Ana");
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("bad\tfalse"))), string.Join("\n", s.Log));
        a.Client.Emit("slow:rob", new MpWriter().Array(1).Text(new string('x', 200)));  // more than the 64 bytes that it takes
        for (int i = 0; i < 6; i++) a.Client.Emit("slow:rob", new MpWriter().Array(1).Int(i));
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("robbed\t2"))), string.Join("\n", s.Log));
        await s.Quiet();
        Assert.DoesNotContain(s.Log, l => l.Contains("robbed\t3") || l.Contains("\t200"));
        Assert.Contains(s.Log, l => l.Contains("sends too much: 'slow:rob'"));

        s.Do("/resource stop slow");
        EventRateLimiter limits = s.Server.Host.EventLimiter;
        Assert.True(await s.Until(() => limits.TryConsume("other", "slow:rob", 5000, 1).Allowed), "the limit stayed after the resource");
    }

    [Fact]
    public async Task WhatIsPrivate_ReachesItsPlayer_AndNobodyElse()
    {
        await using var s = new CoreBench("", null, ("jobs/fxmanifest.lua", Manifest), ("jobs/s.lua", """
            RegisterCommand('tell', function(source, a)
                Player(source).private.code = a[1]
                Player(source).state.job = 'police'
                print('kept', Player(source).private.code, Player(source).state.code, pcall(function() Player(999).private.code = 'x' end))
            end)
            """));
        CoreBench.Person a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea");
        string mine = $"private:{a.Client.Number}", open = $"player:{a.Client.Number}";
        a.Type("tell 4821");
        Assert.True(await s.Until(() => b.Client.State(open, "job") is not null && a.Client.State(mine, "code") is not null), string.Join("\n", s.Log));
        Assert.Equal(ScriptClient.Show(MessagePackCodec.Encode("4821")), a.Client.State(mine, "code"));
        Assert.Contains(s.Log, l => l.Contains("kept\t4821\tnil\ttrue"));

        // Neither the one who was there nor the one who comes later, and its owner cannot write it.
        CoreBench.Person c = await s.EnterAsync("c", "Cai");
        Assert.True(await s.Until(() => c.Client.State(open, "job") is not null), "what is public did not arrive");
        a.Client.Send(new ScriptMessage(ScriptMessageKind.BagSet, mine, Key: "code") { Data = MessagePackCodec.Encode("0000") });
        await s.Quiet();
        Assert.DoesNotContain(b.Client.Got.Concat(c.Client.Got), m => m.Name.StartsWith("private:", StringComparison.Ordinal));
        a.Type("tell 4822");
        Assert.True(await s.Until(() => a.Client.State(mine, "code") == ScriptClient.Show(MessagePackCodec.Encode("4822"))), "the second did not arrive");
        Assert.DoesNotContain(a.Client.Got, m => m.Name == mine && ScriptClient.Show(m.Data) == ScriptClient.Show(MessagePackCodec.Encode("0000")));
    }

    [Fact]
    public async Task ATokenIsNotRepeated_AndWhatEachOneSpendsIsSaid()
    {
        await using var s = new CoreBench("", null,
            ("busy/fxmanifest.lua", Manifest), ("busy/s.lua", """
                local one, two = GetRandomToken(), GetRandomToken(12)
                print('token', #one, #two, one ~= GetRandomToken(), one:match('^%w+$') == one, #GetRandomToken(2))
                CreateThread(function() while true do local t = os.clock() while os.clock() - t < 0.01 do end Wait(50) end end)
                SetTimeout(3000, function() local u = GetResourceUsage() print('spent', u.cpu > 20, u.memory > 0, u.errors, GetResourceUsage('calm').cpu < u.cpu, GetResourceUsage('none')) end)
                """),
            ("calm/fxmanifest.lua", Manifest), ("calm/s.lua", ""));
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("spent\t")), 8000), string.Join("\n", s.Log));
        Assert.Contains(s.Log, l => l.Contains("token\t32\t12\ttrue\ttrue\t8"));
        Assert.Contains(s.Log, l => l.Contains("spent\ttrue\ttrue\t0\ttrue\tnil"));
        s.Do("/resource usage");
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("ms of each second")) && s.Log.Any(l => Regex.IsMatch(l, @"calm +0[.,]\d\d ms/s"))), string.Join("\n", s.Log));
        string[] said = [.. s.Log.Where(l => l.Contains(" ms/s "))];
        Assert.Contains("busy", said[0]);
    }

    [Fact]
    public async Task ItsTexts_AreInFilesByLanguage_AndEachOneReadsTheirs()
    {
        await using var s = new CoreBench("scarlett", null,
            ("shop/fxmanifest.lua", Manifest.Replace("server_script", "dependency 'scarlett'\nshared_script '@scarlett/lib.lua'\nserver_script") + "files { 'locales/*.json' }\n"),
            ("shop/locales/en.json", """{ "found": "You found %s", "apples": { "one": "%d apple", "other": "%d apples" }, "shop": { "title": "Shop" }, "only": "Only here" }"""),
            ("shop/locales/es.json", """{ "found": "Has encontrado %s", "apples": { "one": "%d manzana", "other": "%d manzanas" }, "shop": { "title": "Tienda" } }"""),
            ("shop/locales/pt.json", "{ broken"),
            ("shop/s.lua", """
                local function both(text) return Scarlett.read(text, 'en') .. ' / ' .. Scarlett.read(text, 'es') end
                print(both(Scarlett.t('shop.title')), both(Scarlett.t('only')), both(Scarlett.t('not.there')))
                print(both(Scarlett.t('found', Scarlett.t('apples', 1))), both(Scarlett.t('apples', 3)), both(Scarlett.t('found')))
                """));
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("apples"))), string.Join("\n", s.Log));
        Assert.Contains(s.Log, l => l.Contains("Shop / Tienda\tOnly here / Only here\tnot.there / not.there"));
        Assert.Contains(s.Log, l => l.Contains("You found 1 apple / Has encontrado 1 manzana\t3 apples / 3 manzanas\tYou found %s / Has encontrado %s"));
        Assert.Contains(s.Log, l => l.Contains("locales/pt.json:"));
    }
}
