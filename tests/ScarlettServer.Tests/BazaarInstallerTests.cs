using System.IO;
using ScarlettServer.Services.Bazaar;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class BazaarInstallerTests : IDisposable
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nserver_script 'server.lua'";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ss-bzi-{Guid.NewGuid():N}");
    private readonly FakeHub _hub = new();
    private readonly HashSet<string> _others = [];

    public BazaarInstallerTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => TestFolder.Delete(_dir);

    private BazaarInstaller Installer() => new(_dir, name => _others.Contains(name) || Directory.Exists(Home(name)));
    private string Home(string id) => Path.Combine(_dir, "[bazaar]", id);
    private string Text(string id, string file) => File.ReadAllText(Path.Combine(Home(id), file));

    private (BazaarItem Item, string Zip) Made(string id, string version, (string, string)[] files, string[]? needs = null)
    {
        (string, string)[] all = [("fxmanifest.lua", Manifest), .. files];
        BazaarItem item = _hub.Put(id, version, all, needs);
        string zip = Path.Combine(_dir, $"{id}-{version}.zip");
        File.WriteAllBytes(zip, FakeHub.Zip(all.Select(f => ($"{id}/{f.Item1}", f.Item2)).ToArray()));
        return (item, zip);
    }

    private BazaarChange Install(string id, string version, (string, string)[] files, string[]? needs = null)
    {
        (BazaarItem item, string zip) = Made(id, version, files, needs);
        return Installer().Install(item, zip);
    }

    private BazaarChange Update(string id, string version, params (string, string)[] files)
    {
        (BazaarItem item, string zip) = Made(id, version, files);
        return Installer().Update(item, zip);
    }

    private static BazaarRefusal Refused(Action act) => Assert.Throws<BazaarRefusedException>(act).Why;

    [Fact]
    public void Install_PutsItInItsGroup_AndRemembersIt()
    {
        BazaarChange done = Install("notes", "1.0.0", [("server.lua", "a"), ("html/i.html", "b")]);
        Assert.Equal(("notes", "1.0.0", null), (done.Id, done.Version, done.BackupFolder));
        Assert.Equal("b", Text("notes", "html/i.html"));
        Assert.Equal("1.0.0", Assert.Single(Installer().Installed()).Version);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_dir, ".bazaar", "tmp")));
        Directory.Delete(Home("notes"), recursive: true);  // by hand
        Assert.Empty(Installer().Installed());
    }

    [Fact]
    public void Update_KeepsWhatTheOwnerChanged_AndLeavesTheNewOneBeside()
    {
        Install("notes", "1.0.0", [("server.lua", "one"), ("config.lua", "A = 1"), ("words.lua", "hello"), ("old.lua", "x")]);
        File.WriteAllText(Path.Combine(Home("notes"), "config.lua"), "A = 9");
        File.WriteAllText(Path.Combine(Home("notes"), "words.lua"), "hola");

        BazaarChange done = Update("notes", "1.1.0", ("server.lua", "two"), ("config.lua", "A = 1\nB = 2"), ("words.lua", "hello"));

        Assert.Equal(["config.lua"], done.KeptFiles);          // words.lua did not change in the package: nothing to look at
        Assert.Equal(("two", "A = 9", "A = 1\nB = 2", "hola"), (Text("notes", "server.lua"), Text("notes", "config.lua"), Text("notes", "config.lua.new"), Text("notes", "words.lua")));
        Assert.False(File.Exists(Path.Combine(Home("notes"), "old.lua")));
        Assert.False(File.Exists(Path.Combine(Home("notes"), "words.lua.new")));

        Update("notes", "1.2.0", ("server.lua", "three"), ("config.lua", "A = 1\nB = 2"), ("words.lua", "hello"));
        Assert.Equal("A = 9", Text("notes", "config.lua"));     // the next time it is still the one of the owner
    }

    [Fact]
    public void Update_KeepsTheDataThatTheResourceWrote()
    {
        Install("notes", "1.0.0", [("server.lua", "one")]);
        Directory.CreateDirectory(Path.Combine(Home("notes"), "data"));
        File.WriteAllText(Path.Combine(Home("notes"), "data", "bans.json"), "[1]");
        BazaarChange done = Update("notes", "1.1.0", ("server.lua", "two"));
        Assert.Equal("[1]", Text("notes", "data/bans.json"));
        Assert.Empty(done.KeptFiles);
        Assert.Equal("one", File.ReadAllText(Path.Combine(done.BackupFolder!, "server.lua")));
    }

    [Fact]
    public void Update_ThatFails_LeavesTheOldOneWhole()
    {
        Install("notes", "1.0.0", [("server.lua", "one")]);
        (BazaarItem item, string zip) = Made("notes", "1.1.0", [("server.lua", "two")]);
        File.WriteAllBytes(zip, File.ReadAllBytes(zip)[..60]);
        Assert.Equal(BazaarRefusal.BadPackage, Refused(() => Installer().Update(item, zip)));

        (item, zip) = Made("notes", "1.1.0", [("server.lua", "two")]);
        using (File.Open(Path.Combine(Home("notes"), "server.lua"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => Installer().Update(item, zip));

        Assert.Equal("one", Text("notes", "server.lua"));
        Assert.Equal("1.0.0", Assert.Single(Installer().Installed()).Version);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_dir, ".bazaar", "tmp")));
    }

    [Fact]
    public void Remove_LeavesACopy_AndOnlyTheLastThree()
    {
        for (int i = 0; i < 5; i++)
        {
            Install("notes", $"1.0.{i}", [("server.lua", $"v{i}")]);
            BazaarChange gone = Installer().Remove("notes");
            Assert.Equal($"v{i}", File.ReadAllText(Path.Combine(gone.BackupFolder!, "server.lua")));
        }
        Assert.False(Directory.Exists(Home("notes")));
        Assert.Empty(Installer().Installed());
        Assert.Equal(["v2", "v3", "v4"], Directory.GetDirectories(Path.Combine(_dir, ".bazaar", "backup", "notes")).Select(d => File.ReadAllText(Path.Combine(d, "server.lua"))).Order());
        Assert.Equal(BazaarRefusal.NotInstalled, Refused(() => Installer().Remove("notes")));
    }

    [Fact]
    public void FolderOfTheOwner_IsNotTouched()
    {
        _others.Add("notes");
        Assert.Equal(BazaarRefusal.NameTaken, Refused(() => Install("notes", "1.0.0", [("server.lua", "a")])));
        Assert.False(Directory.Exists(Home("notes")));
    }

    [Fact]
    public void Needs_ComeFirst_AndNeededByAnother_IsNotRemoved()
    {
        Assert.Contains("base", Assert.Throws<BazaarRefusedException>(() => Install("phone", "1.0.0", [("server.lua", "a")], ["base"])).Message);
        Install("base", "1.0.0", [("server.lua", "a")]);
        Install("phone", "1.0.0", [("server.lua", "a")], ["base"]);
        Assert.Contains("phone", Assert.Throws<BazaarRefusedException>(() => Installer().Remove("base")).Message);
        Installer().Remove("phone");
        Installer().Remove("base");
    }

    [Theory]
    [InlineData("notes/../../evil.lua")]
    [InlineData("notes/..\\evil.lua")]
    [InlineData("/notes/evil.lua")]
    [InlineData("C:/evil.lua")]
    [InlineData("other/evil.lua")]
    [InlineData("notes/run.exe")]
    [InlineData("notes/Mod.ASI")]
    [InlineData("notes/a.dll.")]
    [InlineData("notes/con.lua")]
    [InlineData("notes/x.lua:hidden")]
    public void Zip_ThatLeavesItsFolder_OrBringsAProgram_IsRefused(string path)
    {
        BazaarItem item = _hub.Put("notes", "1.0.0", [("fxmanifest.lua", Manifest)]);
        string zip = Path.Combine(_dir, "bad.zip");
        File.WriteAllBytes(zip, FakeHub.Zip(("notes/fxmanifest.lua", Manifest), (path, "x")));
        Assert.Equal(BazaarRefusal.BadPackage, Refused(() => Installer().Install(item, zip)));
        Assert.Empty(Installer().Installed());
        Assert.False(Directory.Exists(Home("notes")));
        Assert.Equal([zip], Directory.GetFiles(_dir, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Zip_WithoutAManifest_IsRefused()
    {
        BazaarItem item = _hub.Put("notes", "1.0.0", [("server.lua", "x")]);
        string zip = Path.Combine(_dir, "bad.zip");
        File.WriteAllBytes(zip, FakeHub.Zip(("notes/server.lua", "x")));
        Assert.Equal(BazaarRefusal.BadPackage, Refused(() => Installer().Install(item, zip)));
    }
}
