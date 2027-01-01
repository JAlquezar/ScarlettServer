using System.IO;
using ScarlettServer.Headless;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A setting with a letter wrong is said, and the file can be looked at without starting the server.</summary>
public sealed class ConfigCheckTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-check-{Guid.NewGuid():N}")).FullName;
    private string ConfigPath => Path.Combine(_dir, "server-config.json");

    public void Dispose() => TestFolder.Delete(_dir);

    private (List<string> Problems, List<string> Notes) Check(string json)
    {
        File.WriteAllText(ConfigPath, json);
        return ServerConfigCheck.OfFile(ConfigPath);
    }

    [Fact]
    public void AKeyWithALetterWrong_IsSaidWhenItStarts_AndStaysInTheFile()
    {
        ServerConfigStore.Save(new ServerConfig { EnableMasterDirectory = false, EnableLanDiscovery = false, AutoBackupEnabled = false, BaseResources = "off", InfoPort = UdpTestServer.FreePort(tcp: true), RelayPort = UdpTestServer.FreePort(tcp: false) }, ConfigPath);
        File.WriteAllText(ConfigPath, File.ReadAllText(ConfigPath).Insert(1, "\n  \"TraficDensity\": 0.5,\n  \"AntiCheatStrikeKickThreshold\": 7,\n  \"ScopeEnterMeters\": 300,"));
        var log = new List<string>();
        ServerConfig config = ServerConfigStore.Load(ConfigPath);
        using (var host = new ServerApiHost(ConfigPath))
        {
            host.Log += line => { lock (log) log.Add(line); };
            host.Start(config);
        }
        string said = Assert.Single(log, l => l.Contains("is not a setting"));
        Assert.Contains("'TraficDensity' is not a setting, and does nothing. Did you mean 'TrafficDensity'?", said);
        Assert.Contains("WARN", said);

        // The save of the panel does not take away what the owner wrote, and the old ones go without a word.
        ServerConfigStore.Save(config, ConfigPath);
        string now = File.ReadAllText(ConfigPath);
        Assert.Contains("\"TraficDensity\": 0.5", now);
        Assert.DoesNotContain("AntiCheatStrikeKickThreshold", now);
        Assert.DoesNotContain("ScopeEnterMeters", now);
    }

    [Fact]
    public void AFileThatTheServerWrites_HasNothingWrong()
    {
        ServerConfigStore.Save(new ServerConfig { RequiredMods = [new ServerModEntry()] }, ConfigPath);
        foreach ((List<string> problems, List<string> notes) in new[] { ServerConfigCheck.OfFile(ConfigPath), Check("{ \"maxPlayers\": 8, \"ScopeRadiusMeters\": 0, \"GameMode\": \"Roleplay\" }") })
        {
            Assert.Empty(problems);
            Assert.Empty(notes);
        }
        Assert.Equal("'AntiCheatStrikeKickThreshold' is not used any more. It can be taken away.", Assert.Single(Check("{ \"AntiCheatStrikeKickThreshold\": 5 }").Notes));
    }

    [Theory]
    [InlineData("{ \"MaxPlayer\": 8 }", "Did you mean 'MaxPlayers'?")]
    [InlineData("{ \"Wibble\": 8 }", "'Wibble' is not a setting, and does nothing.")]
    [InlineData("{ \"MaxPlayers\": \"8\" }", "'MaxPlayers' must be a whole number, and it is \"8\".")]
    [InlineData("{ \"FriendlyFire\": 1 }", "'FriendlyFire' must be true or false, and it is 1.")]
    [InlineData("{ \"RconPassword\": 123456 }", "'RconPassword' must be a text between quotes, and it is number.")]
    [InlineData("{ \"ServerName\": null }", "'ServerName' must be a text between quotes, and it is null.")]
    [InlineData("{ \"TimeScale\": 90 }", "'TimeScale' is 90, and it must be from 0 to 60.")]
    [InlineData("{ \"TrafficDensity\": 2.5 }", "'TrafficDensity' is 2.5, and it must be from 0 to 1.5.")]
    [InlineData("{ \"SyncHzFoot\": 2 }", "'SyncHzFoot' is 2, and it must be from 5 to 60, or 0.")]
    [InlineData("{ \"MaxPlayers\": 0 }", "'MaxPlayers' is 0, and it must be 1 or more.")]
    [InlineData("{ \"Weather\": \"lava\" }", "'Weather' is \"lava\", and it can be: clear, ")]
    [InlineData("{ \"Pvp\": \"maybe\" }", "and it can be: off, opt-in, on, teams.")]
    [InlineData("{ \"MaxPlayers\": 8, \"MaxPlayers\": 9 }", "'MaxPlayers' is there more than once")]
    [InlineData("{ \"RconEnabled\": true, \"RconPassword\": \"x\", \"RconPort\": 27020 }", "'RconPort' and 'InfoPort' are both 27020.")]
    [InlineData("{ \"RelayPort\": 27029 }", "'LanDiscoveryPort' and 'RelayPort' are both 27029.")]
    [InlineData("{ \"RconEnabled\": true }", "'RconPassword' is empty.")]
    [InlineData("{ \"WebAllow\": \"nas.lan, http://x\" }", "'WebAllow' has \"http://x\", that is not a name, an address or a range.")]
    [InlineData("[]", "It must begin with {")]
    [InlineData("{\n \"MaxPlayers\": 8\n \"Region\": \"EU\" }", "It is damaged in line 3")]
    public void SaysWhatIsWrong(string json, string expected)
    {
        Assert.Contains(expected, Assert.Single(Check(json).Problems));
        Assert.Equal(json, File.ReadAllText(ConfigPath));
        Assert.Equal([ConfigPath], Directory.GetFileSystemEntries(_dir));
    }

    [Fact]
    public async Task FromTheConsole_ItAnswersZeroOrOne()
    {
        File.WriteAllText(ConfigPath, "{ \"MaxPlayers\": 8 }");
        TextWriter before = Console.Out;
        var said = new StringWriter();
        try
        {
            Console.SetOut(said);
            Assert.Equal(0, await Program.Main(["--check-config", ConfigPath]));
            Assert.Equal(0, await Program.Main(["--config", ConfigPath, "--check-config"]));
            File.WriteAllText(ConfigPath, "{ \"MaxPlayer\": 8 }");
            Assert.Equal(1, await Program.Main(["--check-config", ConfigPath]));
            Assert.Equal(1, await Program.Main(["--check-config", ConfigPath + ".none"]));
        }
        finally { Console.SetOut(before); }
        Assert.Contains("CONFIG_CHECK ok=True problems=0", said.ToString());
        Assert.Contains("[Error] 'MaxPlayer' is not a setting, and does nothing. Did you mean 'MaxPlayers'?", said.ToString());
        Assert.Equal([ConfigPath], Directory.GetFileSystemEntries(_dir));
    }
}
