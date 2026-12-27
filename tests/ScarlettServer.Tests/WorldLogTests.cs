using System.IO;
using System.Text.Json;
using Xunit;
using ScarlettServer.Services;

namespace ScarlettServer.Tests;

/// <summary>The file of the log of the world, and the order that turns it off.</summary>
public sealed class WorldLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ss-world-{Guid.NewGuid():N}");
    private string[] Files => Directory.Exists(_dir) ? Directory.GetFiles(_dir, WorldLogService.FilePattern).Order(StringComparer.Ordinal).ToArray() : [];

    public void Dispose() => TestFolder.Delete(_dir);

    [Fact]
    public void NothingIsCreated_UntilThereIsSomethingToWrite_AndAfterStoppingItGoesOnInTheSameFile()
    {
        var log = new WorldLogService(_dir);
        log.Flush();
        log.Enabled = false;
        log.Write("off");
        log.Close();
        Assert.Empty(Files);
        log.Enabled = true;
        log.Write("one");
        log.Write("two");
        log.Close();
        log.Write("three");
        log.Close();
        Assert.Equal(["one", "two", "three"], File.ReadAllLines(Assert.Single(Files)));
        Assert.Null(log.Problem);
        Assert.Contains(Files[0], log.Format());
    }

    [Fact]
    public async Task ItReachesTheDiskOnItsOwn_WhileSomebodyReadsIt()
    {
        var log = new WorldLogService(_dir);
        log.Write("one");
        for (long end = Environment.TickCount64 + 5000; Files.Length == 0 || new FileInfo(Files[0]).Length == 0; await Task.Delay(50))
            Assert.True(Environment.TickCount64 < end, "it never reached the disk");
        using (var reader = new StreamReader(new FileStream(Files[0], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
        {
            Assert.Equal("one", reader.ReadLine());
            log.Write("two");
            log.Flush();
            Assert.Equal("two", reader.ReadLine());
        }
        log.Close();
    }

    [Fact]
    public void EachFileHasALimit_AndOnlyTheNewestOnesStay()
    {
        var log = new WorldLogService(_dir, mostBytes: 100, filesKept: 3);
        for (int i = 0; i < 6; i++)
        {
            log.Write($"{i}{new string('x', 150)}");
            log.Flush();
        }
        log.Close();
        Assert.Equal(3, Files.Length);
        Assert.Contains(Files, f => File.ReadAllText(f).StartsWith('5'));
        Assert.DoesNotContain(Files, f => File.ReadAllText(f).StartsWith('0'));
    }

    [Fact]
    public async Task AServer_WritesItFromTheStart_AndTheConsoleTurnsItOff()
    {
        string path = Path.Combine(Path.GetTempPath(), $"ss-worldlog-{Guid.NewGuid():N}.json");
        await using var srv = new UdpTestServer();
        try
        {
            bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path);
            Assert.True(srv.Config.WorldLog);
            await srv.EnterAsync("somebody", "A");
            for (long end = Environment.TickCount64 + 8000; srv.Host.WorldLog.CurrentFile is null; await Task.Delay(50))
                Assert.True(Environment.TickCount64 < end, "a server with somebody inside wrote nothing");
            srv.Host.WorldLog.Flush();
            string file = srv.Host.WorldLog.CurrentFile!;
            string[] Lines()
            {
                using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            }
            Assert.StartsWith("world-", Path.GetFileName(file));
            // The time is the one that the games are told, in milliseconds since 1970.
            Assert.All(Lines(), l => Assert.InRange(JsonDocument.Parse(l).RootElement.GetProperty("t").GetInt64(), DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeMilliseconds(), DateTimeOffset.UtcNow.AddSeconds(1).ToUnixTimeMilliseconds()));
            Assert.True(Run("/worldlog off"));
            Assert.False(ServerConfigStore.Load(path).WorldLog);
            srv.Host.WorldLog.Flush();
            int before = Lines().Length;
            await Task.Delay(1500);
            srv.Host.WorldLog.Flush();
            Assert.Equal(before, Lines().Length);
            Assert.True(Run("/worldlog on"));
            Assert.True(srv.Config.WorldLog);
            for (long end = Environment.TickCount64 + 8000; Lines().Length == before; await Task.Delay(50))
            {
                Assert.True(Environment.TickCount64 < end, "it did not come back");
                srv.Host.WorldLog.Flush();
            }
        }
        finally { File.Delete(path); }
    }
}
