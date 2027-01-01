using System.IO;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The weather that changes by itself, little by little, and the one that the resources ask for.</summary>
public sealed class LiveWeatherTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ItGoesStepByStep_ThroughFineDaysAndStorms()
    {
        var dice = new Random(7);
        var sky = new LiveWeather(dice.NextDouble);
        sky.Ask(LiveWeather.Cycle, 0, Start);
        string[] steps = ["sunny", "clear", "clouds", "overcast", "drizzle", "rain", "thunder"];
        var minutes = new Dictionary<string, int>();
        string before = sky.Now;
        int sameFor = 0;
        for (int minute = 1; minute <= 60 * 24 * 14; minute++)
        {
            bool turned = sky.Step(minute / 5 % 24, Start.AddMinutes(minute));
            Assert.Equal(turned, sky.Now != before);
            if (turned)
            {
                Assert.True(sameFor >= 5, $"{before} lasted {sameFor} minutes");
                int a = Array.IndexOf(steps, before), b = Array.IndexOf(steps, sky.Now);
                if (a >= 0 && b >= 0) Assert.Equal(1, Math.Abs(a - b));
                else Assert.Contains(a < 0 ? sky.Now : before, new[] { "clouds", "overcast" });
                (before, sameFor) = (sky.Now, 0);
            }
            sameFor++;
            minutes[sky.Now] = minutes.GetValueOrDefault(sky.Now) + 1;
        }
        int all = minutes.Values.Sum();
        Assert.Equal(8, minutes.Count);
        Assert.DoesNotContain("hurricane", minutes.Keys);
        Assert.InRange((minutes["drizzle"] + minutes["rain"] + minutes["thunder"]) / (double)all, 0.05, 0.25);
        Assert.True(minutes["thunder"] > 0 && minutes["fog"] > 0);
    }

    [Fact]
    public void WhoComesInHalfway_IsToldHowFarItIs_AndOneThatIsAskedForStays()
    {
        var sky = new LiveWeather(() => 0.99);
        sky.Ask("rain", 10_000, Start);
        Assert.Equal(("clear", 4000, 10_000), sky.ChangeAt(Start.AddSeconds(4)));
        sky.Ask("rain", 10_000, Start.AddSeconds(5));  // again: it goes on
        Assert.Equal(("clear", 6000, 10_000), sky.ChangeAt(Start.AddSeconds(6)));
        Assert.Null(sky.ChangeAt(Start.AddSeconds(10)));
        Assert.False(sky.Step(12, Start.AddHours(5)));
        Assert.Equal(("rain", "rain"), (sky.Now, sky.Setting));
        sky.Ask(LiveWeather.Cycle, 10_000, Start);
        Assert.Equal(("rain", "cycle"), (sky.Now, sky.Setting));
        Assert.True(sky.Step(12, Start.AddHours(1)));
        Assert.Equal(("thunder", ("rain", 0, LiveWeather.OwnMs)), (sky.Now, sky.ChangeAt(Start.AddHours(1))!.Value));
    }

    [Fact]
    public void TheWorldSaysItOnlyWhileItChanges_AndTheOldPluginsReadTheSameAsBefore()
    {
        var world = new WorldSyncService();
        JsonElement Said() => JsonDocument.Parse(world.SerializeCompactState()).RootElement;
        Assert.False(Said().TryGetProperty("weatherFrom", out _));
        world.SetWeather("thunder", 60_000);
        JsonElement now = Said();
        Assert.Equal(("thunder", "clear", 60_000), (now.GetProperty("weather").GetString(), now.GetProperty("weatherFrom").GetString(), now.GetProperty("weatherOver").GetInt32()));
        Assert.InRange(now.GetProperty("weatherMs").GetInt32(), 0, 5000);
        world.SetWeather("fog", 0);
        Assert.False(Said().TryGetProperty("weatherFrom", out _));
        // At the start there is nobody to see it change.
        world.SetEnvironment("rain", 12, 0, 1);
        world.StartClock();
        Assert.Equal(("rain", (string?)null), (world.GetSnapshot().Weather, world.GetSnapshot().WeatherFrom));
    }

    [Fact]
    public async Task AResourceSaysTheWeatherAndTheTime_AndTheOneOfTheOwnerComesBack()
    {
        var log = new List<string>();
        bool Said(string text) { lock (log) return log.Any(l => l.Contains(text)); }
        string All() { lock (log) return string.Join("\n", log); }
        await using var srv = new UdpTestServer(c => c.Weather = "rain", host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            string dir = Path.Combine(host.Resources.DirectoryPath, "a");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
            File.WriteAllText(Path.Combine(dir, "s.lua"), """
                AddEventHandler('scarlett:weatherChanged', function(now, before) print('changed', now, before) end)
                RegisterCommand('sky', function()
                    print('before', ScarlettGetWeather())
                    print('set', ScarlettSetWeather('FOGGY', 20), ScarlettSetWeather('lava'), ScarlettSetTime(21, 30, 0), ScarlettSetTime(25), ScarlettSetTime(21, 30, 90))
                    print('now', ScarlettGetWeather(), GetClockHours(), GetClockMinutes())
                end)
                RegisterCommand('hour', function() print('hour', SetServerTime(8, 15), select(2, ScarlettGetWeather())) end)
                RegisterCommand('late', function() print('late', ScarlettSetTime(3, 0)) end)
                RegisterCommand('cycle', function() print('cycle', ScarlettSetWeather('cycle'), select(2, ScarlettGetWeather())) end)
                """);
        });
        void Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        await c.Quiet(600);
        // The hour stays when the resource has gone, and so it needs the word of the owner.
        Run("/late");
        await c.Until(() => Said("late\tfalse") && Said("add_ace resource.a command.time allow"), "the hour changed without the word of the owner\n" + All());
        srv.Host.Ace.AddAce("resource.a", "command.time");
        Run("/sky");
        await c.Until(() => Said("before\train\tfalse") && Said("set\ttrue\tfalse\ttrue\tfalse\tfalse") && Said("now\tfog\t21\t30") && Said("changed\tfog\train"), "it did not change\n" + All());
        WorldStateSnapshot now = srv.Host.WorldSync.GetSnapshot();
        Assert.Equal(("fog", "rain", 20_000, 0), (now.Weather, now.WeatherFrom, now.WeatherOverMs, now.TimeScale));
        // Another setting of the owner leaves it.
        Run("/traffic 0.5");
        Assert.Equal("fog", srv.Host.WorldSync.GetSnapshot().Weather);
        Run("/cycle");
        await c.Until(() => Said("cycle\ttrue\ttrue"), "it does not change by itself\n" + All());
        Run("/hour");
        await c.Until(() => Said("hour\ttrue\ttrue") && srv.Host.WorldSync.GetSnapshot() is { GameHour: 8, GameMinute: 15 }, "another hour stopped the weather that changes by itself\n" + All());
        srv.Host.SetResourceRunning("a", false);
        await c.Until(() => srv.Host.WorldSync.GetSnapshot().Weather == "rain" && !srv.Host.WorldSync.WeatherNow.Cycling, "the one of the owner did not come back");
        Assert.Equal("rain", srv.Config.Weather);
        Run("/weather cycle");
        Assert.Equal(("cycle", true, "cycle"), (srv.Config.Weather, srv.Host.WorldSync.WeatherNow.Cycling, srv.Host.WorldSync.GetSnapshot().WeatherSetting));
        Run("/weather thunder 0");
        Assert.Equal(("thunder", (string?)null), (srv.Host.WorldSync.GetSnapshot().Weather, srv.Host.WorldSync.GetSnapshot().WeatherFrom));
    }
}
