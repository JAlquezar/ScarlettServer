using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services.Meet;

public enum InviteState { Off, Starting, Ready, NoHub, NotAlone }

/// <summary>What the keeper needs of the rest of the server.</summary>
public sealed record InviteSide
{
    public required string ServerKeyHex { get; init; }
    public required Func<byte[], byte[]> Sign { get; init; }
    public required Func<string> Name { get; init; }
    /// <summary>The address of the hub, or empty when there is none.</summary>
    public required Func<CancellationToken, Task<string>> Hub { get; init; }
    public required HttpClient Http { get; init; }
    /// <summary>The port of the game, and the addresses of this PC in its house.</summary>
    public required int Port { get; init; }
    public required Func<IReadOnlyList<IPAddress>> Inside { get; init; }
    /// <summary>The address of this PC by IPv6, when its port of the game also listens there.</summary>
    public Func<IPAddress?> Six { get; init; } = () => null;
    /// <summary>With which address that server of STUN sees the port of the game.</summary>
    public required Func<string, CancellationToken, Task<IPEndPoint?>> AskOutside { get; init; }
    /// <summary>Writes something from the port of the game, so that the router lets that address in.</summary>
    public required Action<IPEndPoint> OpenTo { get; init; }
    public required IReadOnlyList<string> Stun { get; init; }
}

/// <summary>
/// Keeps the code of the server working: the port of the game stays open in the router because something goes out by it every few seconds, and the hub says
/// who comes with the code, to write to them at the same time as they write here. See /invite.
/// </summary>
public sealed class InviteKeeper : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static readonly int[] WriteAtMs = [0, 150, 450, 1000, 2000, 3500];
    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(20);

    private sealed record Answer(bool Ok, string? SeenAs, string[][]? Knocks);

    private readonly InviteSide _side;
    private readonly CancellationTokenSource _stop = new();
    private volatile IPEndPoint? _outside;
    private volatile bool _otherPortForEach;
    private volatile InviteState _state = InviteState.Starting;
    private long _stamp, _came;

    public InviteKeeper(InviteSide side)
    {
        _side = side;
        Code = InviteCode.Of(side.ServerKeyHex);
        _ = Task.Run(RunAsync);
    }

    public string Code { get; }
    public InviteState State => _state;
    public IPEndPoint? Outside => _outside;
    /// <summary>The router gives a different port for each place, so the one that is known is not the one that a player would need.</summary>
    public bool OtherPortForEach => _otherPortForEach;
    public long Came => Interlocked.Read(ref _came);

    /// <summary>It changed, and how it is now. It comes from another thread.</summary>
    public event Action<InviteState>? Changed;

    private async Task RunAsync()
    {
        try
        {
            await LookOutsideAsync(first: true);
            await Task.WhenAll(KeepOpenAsync(), ListenAsync());
        }
        catch (Exception) when (_stop.IsCancellationRequested) { /* the server closes */ }
    }

    private async Task KeepOpenAsync()
    {
        while (true)
        {
            await Task.Delay(_outside is null ? Refresh / 2 : Refresh, _stop.Token);
            await LookOutsideAsync(first: false);
        }
    }

    private async Task LookOutsideAsync(bool first)
    {
        IPEndPoint? seen = null;
        foreach (string server in _side.Stun)
        {
            IPEndPoint? now = null;
            try { now = await _side.AskOutside(server, _stop.Token); }
            catch (Exception) when (!_stop.IsCancellationRequested) { /* this time nobody says it */ }
            if (now is null) continue;
            if (seen is not null) { _otherPortForEach = !seen.Equals(now); break; }
            seen = now;
            if (!first && _outside is not null) break;  // the second one is only to compare
        }
        _outside = seen;
    }

    private string[] Addresses()
    {
        var all = new List<IPEndPoint>();
        if (_outside is { } outside)
        {
            all.Add(outside);
            if (outside.Port != _side.Port) all.Add(new(outside.Address, _side.Port)); // with the port opened by hand it is this one
        }
        if (_side.Six() is { } six) all.Add(new(six, _side.Port));
        all.AddRange(_side.Inside().Select(a => new IPEndPoint(a, _side.Port)));
        return [.. all.Distinct().Take(6).Select(a => a.ToString())];
    }

    private async Task ListenAsync()
    {
        int failed = 0;
        while (true)
        {
            try
            {
                string hub = await _side.Hub(_stop.Token);
                if (hub.Length == 0) throw new HttpRequestException("no hub");
                string[] addresses = Addresses();
                string name = _side.Name().Trim();
                _stamp = Math.Max(_stamp + 1, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                byte[] said = Encoding.UTF8.GetBytes($"meet-v1|{_side.ServerKeyHex}|{name}|{string.Join(',', addresses)}|{_stamp}");
                var ask = new { serverKeyHex = _side.ServerKeyHex, name, addresses, timestampMs = _stamp, waitSeconds = _state == InviteState.Ready ? 25 : 0, signatureHex = Convert.ToHexString(_side.Sign(said)).ToLowerInvariant() };
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                patience.CancelAfter(TimeSpan.FromSeconds(45));
                using HttpResponseMessage r = await _side.Http.PostAsJsonAsync($"{hub.TrimEnd('/')}/api/v1/meet/listen", ask, patience.Token);
                if (r.StatusCode == HttpStatusCode.Conflict) { await GoAsync(InviteState.NotAlone, 20); continue; }
                r.EnsureSuccessStatusCode();
                Answer? answer = await r.Content.ReadFromJsonAsync<Answer>(Json, patience.Token);
                failed = 0;
                Say(InviteState.Ready);
                foreach (string[] who in answer?.Knocks ?? []) Write(who);
            }
            catch (Exception) when (!_stop.IsCancellationRequested) // whatever it was, it is tried again
            {
                failed++;
                if (failed > 1) Say(InviteState.NoHub);
                await GoAsync(_state, Math.Min(60, 3 * failed));
            }
        }
    }

    private async Task GoAsync(InviteState state, int seconds)
    {
        Say(state);
        await Task.Delay(TimeSpan.FromSeconds(seconds), _stop.Token);
    }

    private void Say(InviteState state)
    {
        if (_state == state) return;
        _state = state;
        Changed?.Invoke(state);
    }

    private void Write(string[] addresses)
    {
        IPEndPoint[] to = [.. addresses.Take(6).Select(a => IPEndPoint.TryParse(a, out IPEndPoint? e) ? e : null).OfType<IPEndPoint>()
            .Where(e => e.Port >= 1024 && (e.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork || Ipv6.IsPublic(e.Address) || e.Address.Equals(IPAddress.IPv6Loopback)))];
        if (to.Length == 0) return;
        Interlocked.Increment(ref _came);
        _ = Task.Run(async () =>
        {
            int at = 0;
            foreach (int ms in WriteAtMs)
            {
                try { await Task.Delay(ms - at, _stop.Token); } catch (OperationCanceledException) { return; }
                at = ms;
                foreach (IPEndPoint e in to) _side.OpenTo(e);
            }
        });
    }

    public void Dispose()
    {
        if (!_stop.IsCancellationRequested) _stop.Cancel();
        _state = InviteState.Off;
    }
}
