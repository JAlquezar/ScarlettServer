using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Restart;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The restart that really restarts: when it is, who hears it, and that the server is open again after it.</summary>
public sealed class RestartTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static List<(int Second, int Left)> Play(RestartPlan plan, int from, int to)
    {
        var said = new List<(int, int)>();
        for (int s = from; s <= to; s++)
            if (plan.Tick(Start.AddSeconds(s)) is { } left) said.Add((s, left));
        return said;
    }

    [Fact]
    public void ThePlannedOne_IsToldFiveTimes_AndThenItIsTime()
    {
        var plan = new RestartPlan();
        plan.Every(60, Start);
        Assert.Equal([(3000, 600), (3300, 300), (3540, 60), (3570, 30), (3590, 10), (3600, 0)], Play(plan, 0, 4000));
        Assert.Null(plan.At);
    }

    [Fact]
    public void AShorterTimeThanTheServerHasBeenOpen_IsNotNow()
    {
        var plan = new RestartPlan();
        plan.Every(600, Start);
        Assert.Empty(Play(plan, 0, 3600 * 5));
        plan.Every(60, Start.AddHours(5));
        Assert.Equal(Start.AddHours(6), plan.At);
        plan.Every(0, Start.AddHours(5));
        Assert.Null(plan.At);
    }

    [Fact]
    public void TheOneThatSomebodyAsksFor_IsToldAtOnce_AndCancellingGoesToTheNextOne()
    {
        var plan = new RestartPlan();
        Assert.False(plan.Cancel());
        plan.In(TimeSpan.FromSeconds(45), Start);
        Assert.Equal([(1, 44), (17, 30), (36, 10)], Play(plan, 1, 14).Concat(Play(plan, 17, 34)).Concat(Play(plan, 36, 40)));
        Assert.True(plan.Cancel());
        Assert.Empty(Play(plan, 41, 100));

        plan.Every(60, Start);
        Assert.True(plan.Cancel());
        Assert.Equal(Start.AddHours(2), plan.At);
    }

    [Fact]
    public async Task IfAPortIsStillTaken_ItTriesAgain_AndGivesUpClosed()
    {
        int opened = 0, closed = 0;
        var said = new List<string>();
        Assert.True(await RestartSteps.RunAsync(() => closed++, () => { if (++opened < 3) throw new IOException("taken"); }, said.Add, TimeSpan.Zero));
        Assert.Equal((3, 3, 2), (opened, closed, said.Count));
        (opened, closed) = (0, 0);
        Assert.False(await RestartSteps.RunAsync(() => closed++, () => { opened++; throw new IOException("taken"); }, said.Add, TimeSpan.Zero, tries: 2));
        Assert.Equal((2, 3), (opened, closed));
    }

    [Fact]
    public async Task ThePlayers_AndTheResources_HearIt_BeforeItHappens()
    {
        var log = new List<string>();
        await using var srv = new UdpTestServer(prepare: host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            string dir = Path.Combine(host.Resources.DirectoryPath, "saves");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
            File.WriteAllText(Path.Combine(dir, "s.lua"), """
                AddEventHandler('txAdmin:events:scheduledRestart', function(e) print('SOON', e.secondsRemaining) end)
                AddEventHandler('txAdmin:events:serverShuttingDown', function(e) print('NOW', e.delay) end)
                """);
        });
        var due = new TaskCompletionSource();
        srv.Host.RestartDue += () => due.TrySetResult();
        string token = await srv.JoinAsync("a", "Ana");

        async Task<List<(string Type, string What)>> Ask(string consumer)
        {
            using HttpResponseMessage res = await srv.Http.GetAsync($"/api/commands/poll?token={token}{consumer}");
            return [.. JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("commands").EnumerateArray()
                .Select(c => (c.GetProperty("type").GetString()!, c.GetProperty("payload").EnumerateObject().First().Value.GetString()!))];
        }

        Assert.True(ConsoleCommandProcessor.TryExecute("/restart 5", srv.Host, srv.Config));
        await due.Task.WaitAsync(TimeSpan.FromSeconds(20));
        foreach (string consumer in new[] { "&consumer=launcher", "" })
        {
            List<(string Type, string What)> heard = await Ask(consumer);
            Assert.Equal(["restart", "announce", "restart", "announce"], heard.Select(h => h.Type));
            Assert.InRange(int.Parse(heard[0].What), 3, 5);
            Assert.Equal("0", heard[2].What);
        }
        lock (log)
        {
            Assert.Contains(log, l => l.Contains("SOON"));
            Assert.Contains(log, l => l.Contains("NOW\t3000"));
        }
    }

    [Fact]
    public void TheConsole_PlansIt_AndKeepsTheOneThatRepeats()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ss-restart-{Guid.NewGuid():N}"), path = Path.Combine(dir, "server-config.json");
        Directory.CreateDirectory(dir);
        try
        {
            var config = new ServerConfig();
            using var host = new ServerApiHost(path);
            var log = new List<string>();
            host.Log += line => { lock (log) log.Add(line); };
            void Do(string line, string answer)
            {
                lock (log) log.Clear();
                Assert.True(ConsoleCommandProcessor.TryExecute(line, host, config, path), line);
                lock (log) Assert.Contains(log, l => l.Contains(answer));
            }
            Do("/restart", "no restart planned");
            Do("/restart cancel", "There was no restart planned");
            Do("/restart 3600", $"restart at {DateTime.Now.AddHours(1):yyyy-MM-dd HH}");
            Do("/restart soon", "Usage");
            Do("/restart -5", "Usage");
            Do("/restart every 360", "each 360 min");
            Assert.Equal(360, ServerConfigStore.Load(path).ScheduledRestartMinutes);
            Do("/restart every 0", "OFF");
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutAWindow_ItOpensAgain_OrEndsForWhoeverOpensIt(bool supervised)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ss-restart-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        Environment.SetEnvironmentVariable("SCARLETT_SUPERVISED", supervised ? "1" : null);
        try
        {
            using var host = new HeadlessServerHost(HeadlessServerHost.ParseArgs(["--config", Path.Combine(dir, "server-config.json"), "--http-port", $"{FreePort(tcp: true)}", "--udp-port", $"{FreePort(tcp: false)}"]));
            (host.Config.EnableMasterDirectory, host.Config.EnableLanDiscovery, host.Config.AutoBackupEnabled, host.Config.BaseResources) = (false, false, false, "off");
            int? ended = null;
            host.MustEnd += code => ended = code;
            host.Start(withBot: false);
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{host.Config.InfoPort}") };
            using HttpResponseMessage joined = await http.JoinAsync(new { playerId = "a", playerName = "Ana" });
            string token = JsonDocument.Parse(await joined.Content.ReadAsStringAsync()).RootElement.GetProperty("sessionToken").GetString()!;

            await host.RestartAsync(TimeSpan.FromMilliseconds(100));

            Assert.Equal(supervised ? 75 : null, ended);
            using HttpResponseMessage asked = await http.GetAsync($"/api/commands/poll?token={token}");
            Assert.Equal(supervised ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, asked.StatusCode);  // open again, and it knows nobody
            Assert.True(host.UdpRelay.IsRunning);
        }
        finally
        {
            Environment.SetEnvironmentVariable("SCARLETT_SUPERVISED", null);
            Directory.Delete(dir, recursive: true);
        }
    }
}
