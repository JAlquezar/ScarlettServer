using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A list of the server that cannot be read is kept with another name, and it is said. The next save does not take it away.</summary>
public sealed class DamagedFilesTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-bad-{Guid.NewGuid():N}")).FullName;
    private string At(string name) => Path.Combine(_dir, name);

    public void Dispose() => TestFolder.Delete(_dir);

    [Fact]
    public void Bans_ThatAreDamaged_AreKeptAndSaid()
    {
        string path = At("bans.json"), torn = "[\n  { \"Id\": \"1\", \"PlayerId\": \"bad\" },\n  { \"Id\": ";
        File.WriteAllText(path, torn);
        var bans = new ModerationService(path);
        Assert.Empty(bans.GetActiveBans());
        bans.BanPlayer("other", "Other", null, "x", null, false);

        Assert.Equal(torn, File.ReadAllText(path + ".bad"));
        Assert.Equal("other", new ModerationService(path).GetActiveBans().Single().PlayerId);
        string said = Assert.Single(DataFile.TakeNotices(_dir));
        Assert.Contains("'bans.json' is damaged (line 3) and is kept as 'bans.json.bad'", said);
        Assert.Empty(DataFile.TakeNotices(_dir));

        // Another one does not take the place of the first.
        File.WriteAllText(path, "nothing");
        bans.Load();
        Assert.Equal(torn, File.ReadAllText(path + ".bad"));
        Assert.Equal("nothing", File.ReadAllText(path + ".bad2"));
    }

    /// <summary>Another program has it open, or there is no permission: it may be fine, so it stays, and is kept before anything is written over it.</summary>
    [Fact]
    public void Bans_ThatCannotBeOpened_AreNotWrittenOver()
    {
        string path = At("bans.json");
        new ModerationService(path).BanPlayer("bad", "Bad", null, "x", null, false);
        string before = File.ReadAllText(path);
        ModerationService bans;
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            bans = new ModerationService(path);
            Assert.Empty(bans.GetActiveBans());
            Assert.ThrowsAny<IOException>(() => bans.BanPlayer("other", "Other", null, "x", null, false));
        }
        Assert.Equal(before, File.ReadAllText(path));
        bans.Load();  // as when the server starts
        Assert.Equal("bad", Assert.Single(bans.GetActiveBans()).PlayerId);
        Assert.Empty(DataFile.TakeNotices(_dir));

        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) bans.Load();
        bans.BanPlayer("other", "Other", null, "x", null, false);
        Assert.Equal(before, File.ReadAllText(path + ".bad"));
        Assert.Contains("'bans.json'", Assert.Single(DataFile.TakeNotices(_dir)));
    }

    [Theory]
    [InlineData("players.json")]
    [InlineData("roles.json")]
    [InlineData("whitelist.json")]
    [InlineData("items.json")]
    [InlineData("rules_accepted.json")]
    [InlineData("webhook_queue.json")]
    [InlineData("staff_governance.json")]
    [InlineData("voice_blocks.json")]
    [InlineData("whitelist_requests.json")]
    [InlineData("ace.json")]
    [InlineData("server_identity.json")]
    public void EveryList_IsKept_AndSaidWhenTheServerStarts(string name)
    {
        string data = Directory.CreateDirectory(At("data")).FullName;
        File.WriteAllText(Path.Combine(data, name), "{ torn");
        var log = new List<string>();
        using (var host = new ServerApiHost(At("server-config.json")))
        {
            host.Log += log.Add;
            host.TellDamagedFiles();
        }
        Assert.Equal("{ torn", File.ReadAllText(Path.Combine(data, name + ".bad")));
        Assert.Contains(log, l => l.Contains("ERROR") && l.Contains($"'{name}' is damaged"));
    }

    [Fact]
    public void AListWithHoles_KeepsTheRest()
    {
        File.WriteAllText(At("bans.json"), "[null, { \"Id\": \"1\", \"PlayerId\": \"bad\" }]");
        Assert.Equal("bad", Assert.Single(new ModerationService(At("bans.json")).GetActiveBans()).PlayerId);
        File.WriteAllText(At("ace.json"), "{ \"Rules\": null, \"Principals\": [null] }");
        Assert.False(new AcePermissionService(At("ace.json")).IsAllowed("group.admin", "command.kick"));
        Assert.Empty(DataFile.TakeNotices(_dir));
    }

    [Fact]
    public void TheConfiguration_IsSaidToo_AndEachDamagedOneIsKeptOnce()
    {
        string path = At("server-config.json");
        File.WriteAllText(path, "{ \"ServerName\": \"Mine\"\n \"MaxPlayers\": 8 }");
        for (int i = 0; i < 3; i++) ServerConfigStore.Load(path);
        Assert.Equal(["server-config.json", "server-config.json.bad"], Directory.GetFiles(_dir).Select(Path.GetFileName).Order());
        Assert.Contains("'server-config.json' is damaged (line 2)", Assert.Single(DataFile.TakeNotices(_dir)));
    }
}
