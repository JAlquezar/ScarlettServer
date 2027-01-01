using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using ScarlettServer.Services;
using ScarlettServer.Services.Bazaar;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A server that is empty and stays with a framework running after one order. The repositories are pretended ones; the real ones run in tools/compat/frameworks.ps1.</summary>
public sealed class FrameworkSetTests
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta5'\n";
    private readonly Source _github = new();
    private readonly List<string> _log = [];

    /// <summary>What GitHub does: a zip with only one folder, whose name nobody chose.</summary>
    private sealed class Source : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Zips { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(Zips.TryGetValue(request.RequestUri!.AbsoluteUri, out byte[]? zip) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zip) } : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private FrameworkRepository Repository(string name, string commit, string into, params (string Path, string Text)[] files)
    {
        _github.Zips[$"https://codeload.github.com/pretend/{name}/zip/{commit}"] = FakeHub.Zip([.. files.Select(f => ($"{name}-{commit}/{f.Path}", f.Text)), ($"{name}-{commit}/.github/workflow.yml", "not for a server")]);
        string lines = string.Concat(files.OrderBy(f => f.Path, StringComparer.Ordinal).Select(f => $"{f.Path}\0{Hex(SHA256.HashData(Encoding.UTF8.GetBytes(f.Text)))}\n"));
        return new FrameworkRepository($"https://github.com/pretend/{name}.git", commit, into, Hex(SHA256.HashData(Encoding.UTF8.GetBytes(lines))));
    }

    private static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
    private static FrameworkSet Set(string id, string core, string version, params FrameworkRepository[] from) => new(id, id.ToUpperInvariant(), core, version, ["Ana"], "MIT", "https://github.com/pretend", "Does it.", "Lo hace.", "", "", 1000, from);

    private FrameworkSet Esx(string version = "2026.1.1", string says = "first") => Set("esx", "es_extended", version, Repository("esx", version.Replace(".", ""), "",
        ("[SQL]/all.sql", "CREATE TABLE `people` (`id` INT NOT NULL AUTO_INCREMENT, `name` VARCHAR(20), PRIMARY KEY (`id`)); INSERT INTO `people` (`name`) VALUES ('Ana');"),
        ("[core]/es_extended/fxmanifest.lua", Manifest + "server_scripts { '@oxmysql/lib/MySQL.lua', 'config.lua', 'server.lua' }"),
        ("[core]/es_extended/config.lua", $"-- {says}\nPay = 10"),
        ("[core]/es_extended/server.lua", $"MySQL.ready(function() print('{says}', Pay, MySQL.scalar.await('SELECT name FROM people'), GetConvar('esx:locale', 'none')) end)")),
        Repository("extra", version.Replace(".", ""), "[standalone]/extra", ("fxmanifest.lua", Manifest + "server_script 's.lua'\ndependency 'es_extended'"), ("s.lua", "print('extra after', GetResourceState('es_extended'))")));

    private FrameworkSet Qb() => Set("qbcore", "qb-core", "2026.1.1", Repository("qb-core", "1", "[qb]/qb-core", ("fxmanifest.lua", Manifest + "server_script 's.lua'"), ("s.lua", "print('qb runs')")));

    private async Task Say(string text)
    {
        for (int i = 0; i < 600 && !Said(text); i++) await Task.Delay(15);
        lock (_log) Assert.True(_log.Any(l => l.Contains(text)), $"'{text}' was not said:\n{string.Join("\n", _log)}");
    }
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }

    private UdpTestServer Open(params FrameworkSet[] sets) => new(c => { c.MasterServerUrl = FakeHub.Url; c.Database = true; c.BaseResources = ""; }, host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        host.UseBazaar(new FakeHub { Offline = true }.Http());  // the hub has nothing to do with it
        host.UseFrameworks(sets, new HttpClient(_github, disposeHandler: false));
    });

    private static Task<BazaarOutcome> Do(UdpTestServer srv, BazaarAction what, string id) => srv.Host.ChangeBazaarAsync(what, id, null, default);
    private static string Home(UdpTestServer srv, string path) => Path.Combine(srv.Host.Resources.DirectoryPath, "[bazaar]", "esx", path);

    [Fact]
    public async Task OneOrder_LeavesItRunning_WithItsTables_AndOnlyOneOfThem()
    {
        I18n.Apply("es");
        await using UdpTestServer srv = Open(Esx(), Qb());
        BazaarOutcome done = await Do(srv, BazaarAction.Install, "esx");
        Assert.True(done.Ok, done.Message);
        await Say("first\t10\tAna\tes");  // its settings, the row of its table and the language of the server
        await Say("extra after\tstarted");
        Assert.False(Directory.Exists(Home(srv, ".github")));
        Assert.Equal("ESX", srv.Host.FromFrameworks()["extra"]);
        Assert.True(srv.Host.CoreOf("esx")!.Running);

        BazaarView view = await srv.Host.ListBazaarAsync(default);
        Assert.Equal([("esx", "2026.1.1"), ("qbcore", null)], view.Frameworks.Select(r => (r.Item.Id, r.Installed)));
        Assert.Empty(view.Others);

        BazaarOutcome second = await Do(srv, BazaarAction.Install, "qbcore");
        Assert.False(second.Ok);
        Assert.Contains("es_extended", second.Message);
        Assert.False(Said("qb runs"));
    }

    [Fact]
    public async Task ItIsStopped_Updated_AndTakenAway_AsOneThing_AndTheFilesOfTheOwnerStay()
    {
        await using UdpTestServer srv = Open(Esx());
        Assert.True((await Do(srv, BazaarAction.Install, "esx")).Ok);
        await Say("first\t10");
        Assert.True(await srv.Host.SetFrameworkWantedAsync("esx", false));
        Assert.False(srv.Host.Resources.IsRunning("es_extended") || srv.Host.Resources.IsRunning("extra"));
        Assert.Equal(["es_extended", "extra"], ServerConfigStore.Load(srv.Host.ConfigFilePath).StoppedResources.Split(',', StringSplitOptions.TrimEntries).Order());
        Assert.True(await srv.Host.SetFrameworkWantedAsync("esx", true));
        Assert.False(await srv.Host.SetFrameworkWantedAsync("nothing", true));

        string config = Home(srv, Path.Combine("[core]", "es_extended", "config.lua"));
        await File.WriteAllTextAsync(config, "Pay = 77");
        srv.Host.UseFrameworks([Esx("2026.2.1", "second")], new HttpClient(_github, disposeHandler: false));
        BazaarView view = await srv.Host.ListBazaarAsync(default);
        Assert.True(Assert.Single(view.Frameworks).CanUpdate);
        BazaarOutcome done = await Do(srv, BazaarAction.Update, "esx");
        Assert.True(done.Ok, done.Message);
        await Say("second\t77");
        Assert.Equal("Pay = 77", await File.ReadAllTextAsync(config));
        Assert.True(File.Exists(config + ".new"));

        done = await Do(srv, BazaarAction.Remove, "esx");
        Assert.True(done.Ok, done.Message);
        Assert.False(Directory.Exists(Home(srv, "")));
        Assert.Null(srv.Host.Resources.Find("es_extended"));
        Assert.Null(srv.Host.CoreOf("esx"));
    }

    [Fact]
    public async Task WhatIsNotTheOneThatWasTried_IsNotInstalled()
    {
        FrameworkSet good = Esx();
        FrameworkSet bad = good with { Repositories = [good.Repositories[0], good.Repositories[1] with { ContentSha256 = new string('0', 64) }] };
        FrameworkSet gone = Set("qbcore", "qb-core", "1", new FrameworkRepository("https://github.com/pretend/none.git", "1", "", new string('0', 64)));
        await using UdpTestServer srv = Open(bad, gone);
        foreach (string id in new[] { "esx", "qbcore" })
        {
            BazaarOutcome done = await Do(srv, BazaarAction.Install, id);
            Assert.False(done.Ok);
            Assert.False(Directory.Exists(Path.Combine(srv.Host.Resources.DirectoryPath, "[bazaar]", id)));
        }
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(srv.Host.Resources.DirectoryPath, ".bazaar", "tmp")));
        Assert.Null(srv.Host.Resources.Find("es_extended"));
    }

    [Fact]
    public void TheOnesOfTheProgram_ComeFromTheirRepositories_AtOneCommit()
    {
        Assert.Equal(["esx", "qbcore"], FrameworkSets.All.Select(s => s.Id));
        foreach (FrameworkSet s in FrameworkSets.All)
        {
            Assert.True(BazaarItem.IsName(s.Id) && BazaarItem.IsName(s.Version) && ServerApiHost.IsFramework(s.Core));
            Assert.All(new[] { s.SummaryEn, s.SummaryEs, s.SummaryPt, s.LimitsEn, s.LimitsEs, s.LimitsPt, s.License, s.Homepage }, t => Assert.NotEmpty(t));
            Assert.All(s.Repositories, r =>
            {
                Assert.Matches("^https://github\\.com/[\\w-]+/[\\w-]+\\.git$", r.Url);
                Assert.Matches("^[0-9a-f]{40}$", r.Commit);
                Assert.Matches("^[0-9a-f]{64}$", r.ContentSha256);
                Assert.DoesNotContain("..", r.Into);
            });
            Assert.Equal(s.Repositories.Length, s.Repositories.Select(r => r.Into).Distinct().Count());
        }
    }
}
