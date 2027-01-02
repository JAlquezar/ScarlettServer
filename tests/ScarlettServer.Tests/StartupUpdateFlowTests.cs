using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Whatever happens with the update, the program opens. And it never touches the files of a server in use.</summary>
public sealed class StartupUpdateFlowTests
{
    private sealed class Steps : IProgress<StartupUpdateStep>
    {
        public List<StartupUpdateStep> Seen { get; } = [];
        public void Report(StartupUpdateStep value) { lock (Seen) Seen.Add(value); }
    }

    private static readonly HostReleaseInfo Newer = new("v99.0.0", "a.zip", "https://x/a.zip", new string('a', 64), 10, "", true);
    private readonly Steps _steps = new();
    private int _installs;

    private StartupUpdateFlow Flow(HostUpdateCheck found, Func<IProgress<double>, CancellationToken, Task>? download = null, bool other = false) =>
        new(_ => Task.FromResult(found), async (_, progress, ct) =>
        {
            _installs++;
            if (download is not null) await download(progress, ct);
            else { progress.Report(0.5); progress.Report(1); }
            return "new.exe";
        }, () => other);

    private static HostUpdateCheck Found(HostReleaseInfo release) => new(UpdateCheckState.Available, release, "");

    [Fact]
    public async Task NewerRelease_InstallsAndRestarts()
    {
        StartupUpdateResult result = await Flow(Found(Newer)).RunAsync(_steps, default);
        Assert.Equal(new StartupUpdateResult(StartupUpdateOutcome.Restart, "v99.0.0", "", "new.exe"), result);
        Assert.Equal(
            [StartupUpdateStage.Checking, StartupUpdateStage.Downloading, StartupUpdateStage.Downloading, StartupUpdateStage.Installing],
            _steps.Seen.Select(s => s.Stage));
        Assert.Equal([0, 0, 0.5, 1], _steps.Seen.Select(s => s.Fraction));
    }

    [Fact]
    public async Task UpToDate_DoesNotInstall()
    {
        StartupUpdateResult result = await Flow(new(UpdateCheckState.UpToDate, Newer, "")).RunAsync(_steps, default);
        Assert.Equal(StartupUpdateOutcome.UpToDate, result.Outcome);
        Assert.Equal(0, _installs);
    }

    [Fact]
    public async Task Unreachable_Opens()
    {
        StartupUpdateResult result = await Flow(new(UpdateCheckState.Unreachable, null, "GitHub: 403")).RunAsync(_steps, default);
        Assert.Equal((StartupUpdateOutcome.Unreachable, "GitHub: 403"), (result.Outcome, result.Detail));
    }

    [Fact]
    public async Task FromHub_NotifiesWithoutInstalling()
    {
        StartupUpdateResult result = await Flow(Found(Newer with { FromHub = true })).RunAsync(_steps, default);
        Assert.Equal(StartupUpdateOutcome.NotifyOnly, result.Outcome);
        Assert.Equal(0, _installs);
    }

    [Fact]
    public async Task OtherInstance_NotifiesWithoutInstalling()
    {
        StartupUpdateResult result = await Flow(Found(Newer), other: true).RunAsync(_steps, default);
        Assert.Equal(StartupUpdateOutcome.NotifyOnly, result.Outcome);
        Assert.Equal(0, _installs);
    }

    [Fact]
    public async Task SlowCheck_IsUnreachable()
    {
        var flow = new StartupUpdateFlow(
            async ct => { await Task.Delay(Timeout.Infinite, ct); return Found(Newer); },
            (_, _, _) => Task.FromResult(""), () => false) { CheckLimit = TimeSpan.FromMilliseconds(60) };
        Assert.Equal(StartupUpdateOutcome.Unreachable, (await flow.RunAsync(_steps, default)).Outcome);
    }

    [Fact]
    public async Task StalledDownload_IsFailed()
    {
        StartupUpdateFlow flow = Flow(Found(Newer), async (p, ct) => { p.Report(0.4); await Task.Delay(Timeout.Infinite, ct); });
        flow.StallLimit = TimeSpan.FromMilliseconds(60);
        StartupUpdateResult result = await flow.RunAsync(_steps, default);
        Assert.Equal((StartupUpdateOutcome.Failed, "v99.0.0"), (result.Outcome, result.Tag));
        Assert.NotEmpty(result.Detail);
    }

    [Fact]
    public async Task SlowButAliveDownload_Restarts()
    {
        StartupUpdateFlow flow = Flow(Found(Newer), async (p, ct) =>
        {
            for (int i = 1; i <= 8; i++) { await Task.Delay(250, ct); p.Report(i / 8.0); }
        });
        flow.StallLimit = TimeSpan.FromMilliseconds(1500);  // in total it takes longer than this, and a busy computer pauses less
        Assert.Equal(StartupUpdateOutcome.Restart, (await flow.RunAsync(_steps, default)).Outcome);
    }

    [Fact]
    public async Task SlowInstall_IsNotAStalledDownload()
    {
        StartupUpdateFlow flow = Flow(Found(Newer), async (p, ct) => { p.Report(1); await Task.Delay(300, ct); });
        flow.StallLimit = TimeSpan.FromMilliseconds(60);
        Assert.Equal(StartupUpdateOutcome.Restart, (await flow.RunAsync(_steps, default)).Outcome);
    }

    [Fact]
    public async Task Skip_DuringDownload_IsSkipped()
    {
        using var skip = new CancellationTokenSource();
        StartupUpdateFlow flow = Flow(Found(Newer), async (_, ct) => { skip.CancelAfter(30); await Task.Delay(Timeout.Infinite, ct); });
        Assert.Equal(StartupUpdateOutcome.Skipped, (await flow.RunAsync(_steps, skip.Token)).Outcome);
    }

    [Fact]
    public async Task InstallThrows_IsFailed_WithReason()
    {
        StartupUpdateResult result = await Flow(Found(Newer), (_, _) => throw new InvalidDataException("bad SHA-256")).RunAsync(_steps, default);
        Assert.Equal((StartupUpdateOutcome.Failed, "bad SHA-256"), (result.Outcome, result.Detail));
    }

    [Theory]
    [InlineData(true, 0, true)]
    [InlineData(false, 0, false)]   // the owner turned it off
    [InlineData(true, 1234, false)] // it has just been updated: a release with the wrong number would restart it forever
    public void ShouldRun(bool autoCheck, int waitPid, bool expected) =>
        Assert.Equal(expected, StartupUpdateFlow.ShouldRun(autoCheck, waitPid));

    [WindowsFact("Linux lets anybody replace a file that is open")]
    public async Task LockedTarget_RollsBack()
    {
        string root = Path.Combine(Path.GetTempPath(), $"scarlett-srv-locked-{Guid.NewGuid():N}");
        string install = Path.Combine(root, "install"), payload = Path.Combine(root, "payload"), zip = Path.Combine(root, "u.zip");
        Directory.CreateDirectory(install);
        Directory.CreateDirectory(payload);
        try
        {
            foreach (string name in new[] { "a.txt", "ScarlettServer.exe", "z.dll" })
            {
                await File.WriteAllTextAsync(Path.Combine(install, name), "old");
                await File.WriteAllTextAsync(Path.Combine(payload, name), "new");
            }
            ZipFile.CreateFromDirectory(payload, zip);
            string sha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(zip)));

            using (new FileStream(Path.Combine(install, "z.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
                await Assert.ThrowsAnyAsync<IOException>(() => ServerUpdater.ApplyFromZipAsync(zip, sha, 0, install));

            Assert.Equal(["ScarlettServer.exe", "a.txt", "z.dll"], Directory.GetFiles(install).Select(Path.GetFileName).Order(StringComparer.Ordinal));
            foreach (string file in Directory.GetFiles(install))
                Assert.Equal("old", await File.ReadAllTextAsync(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
