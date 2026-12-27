using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What a server without a window writes about updates: each thing once, not every 30 minutes.</summary>
public sealed class UpdateNoticeLoopTests
{
    private readonly List<string> _said = [];
    private HostUpdateCheck _answer = UpToDate;
    private bool _enabled = true;
    private int _asked;

    private static readonly HostUpdateCheck UpToDate = new(UpdateCheckState.UpToDate, null, "");
    private static readonly HostUpdateCheck Down = new(UpdateCheckState.Unreachable, null, "GitHub: 403");
    private static HostUpdateCheck New(string tag) => new(UpdateCheckState.Available, new(tag, "", "", null, 0, "https://page", true), "");

    private async Task Ask(HostUpdateCheck answer)
    {
        _loop ??= new UpdateNoticeLoop(() => _enabled, _ => { _asked++; return Task.FromResult(_answer); }, _said.Add);
        _answer = answer;
        await _loop.CheckOnceAsync(default);
    }

    private UpdateNoticeLoop? _loop;

    [Fact]
    public async Task EachVersionIsSaidOnce()
    {
        await Ask(New("v99.0.0"));
        await Ask(New("v99.0.0"));
        await Ask(New("v99.1.0"));
        Assert.Equal(2, _said.Count);
        Assert.Contains("v99.0.0", _said[0]);
        Assert.Contains("https://page", _said[0]);
        Assert.Contains("v99.1.0", _said[1]);
    }

    [Fact]
    public async Task NotBeingAbleToCheckIsSaidOnceUntilItRecovers()
    {
        await Ask(Down);
        await Ask(Down);
        Assert.Single(_said);
        Assert.Contains("403", _said[0]);
        await Ask(UpToDate);
        await Ask(Down);
        Assert.Equal(2, _said.Count);
    }

    [Fact]
    public async Task UpToDateSaysNothing()
    {
        await Ask(UpToDate);
        Assert.Empty(_said);
    }

    [Fact]
    public async Task TurnedOff_DoesNotAsk()
    {
        _enabled = false;
        await Ask(New("v99.0.0"));
        Assert.Equal(0, _asked);
        Assert.Empty(_said);
    }

    [Fact]
    public async Task Run_RepeatsUntilItIsStopped()
    {
        using var stop = new CancellationTokenSource();
        var loop = new UpdateNoticeLoop(() => true, _ => { if (++_asked == 3) stop.Cancel(); return Task.FromResult(UpToDate); }, _said.Add);
        await loop.RunAsync(TimeSpan.FromMilliseconds(5), stop.Token);
        Assert.Equal(3, _asked);
    }
}
