using System.IO;
using System.Text.Json.Nodes;
using ScarlettServer.Services;
using ScarlettServer.Services.Bazaar;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Updating the server is enough to have the new scripts of Scarlett, and what the owner changed stays.</summary>
public sealed class OfficialResourcesTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("scarlett-official-").FullName;
    private readonly List<string> _log = [];
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }

    /// <summary>A server that brought an old one from the bazaar, and whose owner changed what they wanted.</summary>
    private UdpTestServer Open(string id, string version, params (string Path, string Text)[] changes) => new(c => c.BaseResources = "", prepare: host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        var files = new (string, string)[] { ("fxmanifest.lua", $"fx_version 'cerulean'\ngame 'gta6'\nversion '{version}'\nclient_script 'client.lua'\nshared_script 'config.lua'\n"), ("client.lua", "-- old"), ("config.lua", "Config = {}") };
        BazaarItem item = new FakeHub().Put(id, version, files);
        string zip = Path.Combine(_dir, "old.zip");
        File.WriteAllBytes(zip, FakeHub.Zip(files.Select(f => ($"{id}/{f.Item1}", f.Item2)).ToArray()));
        var installer = new BazaarInstaller(host.Resources.DirectoryPath, _ => false);
        installer.Install(item, zip);
        foreach ((string path, string text) in changes) File.WriteAllText(Path.Combine(installer.Home(id), path), text);
    });

    private static string Home(UdpTestServer s, string id) => new BazaarInstaller(s.Host.Resources.DirectoryPath, _ => false).Home(id);

    [Fact]
    public void All_CanBePacked_AndOpenedAsAnyOther()
    {
        Assert.Equal(["scarlett-bank", "scarlett-builder", "scarlett-city", "scarlett-contacts", "scarlett-daily", "scarlett-escort", "scarlett-events", "scarlett-garage", "scarlett-gestures", "scarlett-groups", "scarlett-heists", "scarlett-lab", "scarlett-loadscreen", "scarlett-phone", "scarlett-postals", "scarlett-races", "scarlett-radio", "scarlett-roleplay", "scarlett-safezones", "scarlett-territories", "scarlett-try"], OfficialResources.Names.Order());
        foreach (string id in OfficialResources.Names)
        {
            string zip = Path.Combine(_dir, id + ".zip"), folder = Path.Combine(_dir, "open", id);
            BazaarItem item = OfficialResources.Pack(id, zip);
            BazaarPackage.Extract(zip, id, folder);
            Assert.Equal(item.Version, ManifestParser.LoadFromFolder(folder)!.Version);
            string source = Path.Combine(OfficialScript.Repo, "bazaar", id);
            Assert.Equal(BazaarLedger.FilesOf(source).OrderBy(f => f.Key), BazaarLedger.FilesOf(folder).OrderBy(f => f.Key));
        }
    }

    /// <summary>The window of the server says what each one is before it is turned off.</summary>
    [Fact]
    public void EachModule_HasItsNameInEachLanguage()
    {
        foreach (string language in new[] { "en", "es", "pt" })
        {
            JsonObject words = JsonNode.Parse(File.ReadAllText(Path.Combine(OfficialScript.Repo, "locales", language + ".json")))!["strings"]!.AsObject();
            foreach (BaseResources.Module m in BaseResources.Modules) Assert.True(words.ContainsKey("str.srv.mod_" + m.Id) && words.ContainsKey($"str.srv.mod_{m.Id}_about"), m.Id + " " + language);
        }
    }

    [Theory]
    [InlineData("scarlett-lab")]
    [InlineData("scarlett-phone")]
    public async Task AnOldOne_IsTheNewOne_WhenTheServerStarts(string id)
    {
        await using UdpTestServer srv = Open(id, "1.0.0", ("config.lua", "Config = { mine = true }"), ("reports.md", "kept"));
        string version = OfficialResources.VersionOf(id)!;
        Assert.Equal(version, srv.Host.Resources.GetParsedManifest(id)!.Version);
        Assert.True(srv.Host.Resources.IsRunning(id));
        Assert.False(srv.Host.Resources.IsBase(id));
        Assert.True(Said(id) && Said(version) && Said("config.lua.new"));
        Assert.Equal("Config = { mine = true }", File.ReadAllText(Path.Combine(Home(srv, id), "config.lua")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(Home(srv, id), "reports.md")));
        Assert.NotEqual("-- old", File.ReadAllText(Path.Combine(Home(srv, id), "client.lua")));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(srv.Host.Resources.DirectoryPath)!, "*.zip", SearchOption.AllDirectories));
    }

    /// <summary>The bazaar sends them as GitHub has them. With other line ends, a file that did not change would look new to who changed it.</summary>
    [Fact]
    public void All_HaveTheBytesOfTheBazaar()
    {
        foreach (string file in Directory.EnumerateFiles(Path.Combine(OfficialScript.Repo, "bazaar"), "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f) is ".lua" or ".js" or ".html" or ".css"))
            Assert.False(File.ReadAllBytes(file).Contains((byte)'\r'), file);
    }

    [Theory]
    [InlineData("scarlett-lab", "99.0.0")]   // from a hub that is ahead of this server
    [InlineData("scarlett-lab", "mine")]     // nobody knows whether it is older
    [InlineData("notes", "1.0.0")]           // of somebody else
    public async Task TheOthers_StayAsTheyAre(string id, string version)
    {
        await using UdpTestServer srv = Open(id, version);
        Assert.Equal("-- old", File.ReadAllText(Path.Combine(Home(srv, id), "client.lua")));
        Assert.Equal(version, srv.Host.Resources.GetParsedManifest(id)!.Version);
    }

    [Fact]
    public async Task TheBazaar_DoesNotOfferThePhone_ThatIsAlreadyHere()
    {
        var hub = new FakeHub();
        foreach (string id in new[] { "scarlett-phone", "scarlett-lab" }) hub.Put(id, "1.0.0", [("fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\n")]);
        await using var srv = new UdpTestServer(c => { c.BaseResources = ""; c.MasterServerUrl = FakeHub.Url; }, host => host.UseBazaar(hub.Http()));
        Assert.Equal(["scarlett-lab"], (await srv.Host.ListBazaarAsync(default)).Rows.Select(r => r.Item.Id));
        Assert.True(ConsoleCommandProcessor.TryExecute("/base scarlett-phone off", srv.Host, srv.Config));
        Assert.Equal(2, (await srv.Host.ListBazaarAsync(default)).Rows.Count);
    }
}
