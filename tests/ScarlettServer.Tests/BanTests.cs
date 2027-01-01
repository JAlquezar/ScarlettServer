using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A ban is taken away from the console and from the API too, and it is written down who did it.</summary>
public sealed class BanTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-ban-{Guid.NewGuid():N}")).FullName;
    private readonly ServerConfig _config = new() { BaseResources = "off", EnableMasterDirectory = false, EnableLanDiscovery = false, AutoBackupEnabled = false, AdminApiKey = "ban-tests-key-1234" };
    private readonly ServerApiHost _host;
    private readonly List<string> _log = [];
    private string ConfigPath => Path.Combine(_dir, "server-config.json");

    public BanTests()
    {
        ServerConfigStore.Save(_config, ConfigPath);
        _host = new ServerApiHost(ConfigPath);
        _host.Log += line => { lock (_log) _log.Add(line); };
    }

    public void Dispose()
    {
        _host.Dispose();
        TestFolder.Delete(_dir);
    }

    private void Do(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, _host, _config, ConfigPath), line);
    private string[] Banned => [.. _host.Moderation.GetActiveBans().Select(b => b.PlayerId ?? b.IpAddress!).Order()];

    [Fact]
    public void Unban_ByNumberIdAddressOrName()
    {
        ModerationService bans = _host.Moderation;
        string number = bans.BanPlayer("p-1", "Ana", null, "x", null, false).Id;
        bans.BanPlayer("p-2", "Eve", null, "x", null, false);
        bans.BanPlayer("p-3", "Zoe", "10.0.0.5", "x", null, true);
        bans.BanPlayer("p-4", "Luis Miguel", null, "x", null, false);
        Do($"/unban {number}");
        Assert.Equal(["p-2", "p-3", "p-4"], Banned);
        Do("/unban p-2");
        Do("/unban 10.0.0.5");
        Assert.Equal(["p-4"], Banned);
        Do("/unban luis miguel");
        Assert.Empty(Banned);
        Assert.Empty(new ModerationService(Path.Combine(_dir, "data", "bans.json")).GetActiveBans());
        Assert.Contains(_log, l => l.Contains("Unban") && l.Contains("Luis Miguel"));
        Assert.Contains("actor=Console action=unban target=Luis Miguel", File.ReadAllText(Path.Combine(_host.Logs.LogsDirectory, "audit.log")));
    }

    /// <summary>The names are chosen by the players: one that is of two takes none away.</summary>
    [Fact]
    public void Unban_OfANameThatSeveralHave_TakesNoneAway()
    {
        _host.Moderation.BanPlayer("p-1", "Ana", null, "x", null, false);
        _host.Moderation.BanPlayer("p-2", "ana", null, "x", null, false);
        _host.Moderation.BanPlayer("p-3", "p-1", null, "x", null, false);  // the name of one is the id of another
        Do("/unban Ana");
        Assert.Equal(["p-1", "p-2", "p-3"], Banned);
        Assert.Contains(_log, l => l.Contains("Several bans have the name 'Ana'"));
        Do("/unban p-1");
        Assert.Equal(["p-2", "p-3"], Banned);
        Do("/unban nobody");
        Assert.Contains(_log, l => l.Contains("There is no ban of 'nobody'"));
        Do("/unban");
        Do("/bans");
        Assert.Contains(_log, l => l.Contains("Bans -> 2"));
    }

    [Theory]
    [InlineData("30m", 30)]
    [InlineData("2h", 120)]
    [InlineData("7D", 7 * 24 * 60)]
    [InlineData("4w", 28 * 24 * 60)]
    [InlineData("0h", 0)]
    [InlineData("h", 0)]
    [InlineData("-2h", 0)]
    [InlineData("2 h", 0)]
    [InlineData("99999d", 0)]
    [InlineData("20", 0)]
    [InlineData("", 0)]
    public void Time_IsANumberAndALetter(string text, int minutes)
    {
        Assert.Equal(minutes > 0, ModerationService.TryParseTime(text, out TimeSpan time));
        Assert.Equal(minutes, time.TotalMinutes);
    }

    [Fact]
    public async Task TheApi_ListsThemAndTakesThemAway()
    {
        (_config.InfoPort, _config.RelayPort) = (UdpTestServer.FreePort(tcp: true), UdpTestServer.FreePort(tcp: false));
        _host.Start(_config);
        using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{_config.InfoPort}") };
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/admin/bans")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsJsonAsync("/api/admin/unban", new { playerId = "p-1" })).StatusCode);
        http.DefaultRequestHeaders.Add("X-Admin-Key", _config.AdminApiKey);
        string number = _host.Moderation.BanPlayer("p-1", "Ana", null, "why", TimeSpan.FromHours(2), false).Id;
        _host.Moderation.BanPlayer("p-2", "Eve", null, "x", null, false);

        using JsonDocument list = JsonDocument.Parse(await http.GetStringAsync("/api/admin/bans"));
        Assert.Equal(2, list.RootElement.GetProperty("bans").GetArrayLength());
        Assert.Contains("\"why\"", list.RootElement.GetRawText());
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsJsonAsync("/api/admin/unban", new { banId = number })).StatusCode);
        Assert.Equal(["p-2"], Banned);
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsJsonAsync("/api/admin/unban", new { banId = number })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/admin/unban", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsJsonAsync("/api/admin/unban", new { playerId = "P-2" })).StatusCode);
        Assert.Empty(Banned);
    }
}
