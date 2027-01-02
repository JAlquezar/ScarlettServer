using System.IO;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class LogRotationTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"scarlett-log-rotation-{Guid.NewGuid():N}");
    private string Logs => Path.Combine(_folder, "logs");
    private FileInfo[] Files(string pattern) => new DirectoryInfo(Logs).GetFiles(pattern);

    [Fact]
    public void AResourceThatWritesWithoutRest_DoesNotFillTheDisk()
    {
        var log = new ServerLogService(_folder, mostBytesOfAFile: 2_000, mostBytes: 10_000);
        for (int i = 0; i < 1_000; i++) log.WriteLog("INFO", "script", $"line {i} {new string('x', 60)}");

        FileInfo[] files = Files("server-*.log");
        Assert.True(files.Length > 2, $"{files.Length} files");
        Assert.InRange(files.Sum(f => f.Length), 1, 14_000);
        FileInfo today = Assert.Single(files, f => !f.Name.Contains('_'));  // the one of today keeps its name: the report looks for it
        Assert.Contains("line 999 ", files.Where(f => f.Length > 0).Select(f => File.ReadAllText(f.FullName)).Aggregate(string.Concat));
        Assert.InRange(today.Length, 1, 2_200);
    }

    [Fact]
    public void WhatIsOlderThanAMonth_GoesAway_AndNothingElse()
    {
        Directory.CreateDirectory(Logs);
        foreach ((string name, int days) in new[] { ("server-2026-01-01.log", 40), ("server-2026-02-01.log", 20), ("audit.log", 90), ("world-20260101-000000.jsonl", 90), ("mine.txt", 90) })
        {
            File.WriteAllText(Path.Combine(Logs, name), "old");
            File.SetLastWriteTimeUtc(Path.Combine(Logs, name), DateTime.UtcNow.AddDays(-days));
        }

        new ServerLogService(_folder).WriteLog("INFO", "server", "hello");

        Assert.False(File.Exists(Path.Combine(Logs, "server-2026-01-01.log")));
        foreach (string stays in new[] { "server-2026-02-01.log", "audit.log", "world-20260101-000000.jsonl", "mine.txt" })
            Assert.True(File.Exists(Path.Combine(Logs, stays)), stays);
    }

    [Fact]
    public void TheAudit_KeepsTheOneBefore()
    {
        var log = new ServerLogService(_folder, mostBytesOfAFile: 1_000);
        for (int i = 0; i < 40; i++) log.WriteAudit("host", "kick", $"player{i}");

        Assert.Contains("target=player39", log.ReadRecentAudit());
        Assert.InRange(Files("audit*.log").Sum(f => f.Length), 1_000, 2_300);
        Assert.Equal(2, Files("audit*.log").Length);
    }

    public void Dispose() => TestFolder.Delete(_folder);
}
