using System.Net;
using System.Net.Http;

namespace ScarlettServer.Services.Ports;

/// <summary>How it is going with the router.</summary>
public enum RouterState
{
    /// <summary>/ports off, or a program that does not touch the network.</summary>
    Off,
    Looking,
    /// <summary>Both ports come to this PC.</summary>
    Open,
    /// <summary>This PC is in the Internet by itself, as the ones that are rented.</summary>
    NotNeeded,
    NoNetwork,
    NoRouter,
    Refused,
    /// <summary>The port goes to another PC of the house.</summary>
    Taken,
}

/// <param name="Detail">Who has the port, or what the router said.</param>
public sealed record RouterReport(RouterState State, string Detail = "", IPAddress? Local = null, IPAddress? Router = null, IPAddress? Outside = null)
{
    public AddressKind OutsideKind => Outside is null ? AddressKind.None : NetworkWay.KindOf(Outside);
}

/// <summary>
/// Asks the router to let players in, and again before it forgets it. When the server closes it takes back what it opened, and nothing else:
/// a port that the owner gave by hand, or that belongs to another PC, stays as it was. It never makes the server wait.
/// </summary>
public sealed class PortKeeper : IDisposable
{
    private const int LeaseSeconds = 3600, WrongArguments = 402, NothingThere = 714, AlreadyThere = 718, OnlyForever = 725;

    private sealed record Given(string Protocol, int Port);

    private readonly object _gate = new();
    // Opening and closing go one after another in _work, so only one of them touches these two.
    private readonly List<Given> _mine = [];
    private RouterControl? _router;
    private CancellationTokenSource? _running;
    private Task _work = Task.CompletedTask;
    private volatile RouterReport _report = new(RouterState.Off);

    /// <summary>The networks of this PC. Only the programs give it: without it nothing is asked to any router, and so a test never opens a port of the house.</summary>
    public Func<IReadOnlyList<NetworkWay>>? Ways { get; set; }

    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(4);
    public TimeSpan Renewal { get; init; } = TimeSpan.FromMinutes(20);
    public TimeSpan Retry { get; init; } = TimeSpan.FromMinutes(10);

    public RouterReport Report => _report;
    /// <summary>The answer of the router is another one. It comes from another thread.</summary>
    public event Action<RouterReport>? Changed;

    /// <param name="name">What the router writes beside the port, so that the next start knows that it is its own.</param>
    public void Start(int tcp, int udp, string name)
    {
        lock (_gate)
        {
            if (Ways is null || _running is not null) return;
            _running = new CancellationTokenSource();
            CancellationToken ct = _running.Token;
            Task before = _work;
            _report = new(RouterState.Looking);
            _work = Task.Run(() => KeepAsync(before, [new("TCP", tcp), new("UDP", udp)], name, ct), CancellationToken.None);
        }
    }

    /// <summary>For whoever closes the program. A router that does not answer does not hold it, and it forgets the ports by itself in an hour.</summary>
    public Task CloseAsync() => Task.WhenAny(StopAsync(), Task.Delay(TimeSpan.FromSeconds(3)));

    /// <summary>Takes back what was opened.</summary>
    public Task StopAsync()
    {
        lock (_gate)
        {
            if (_running is null) return _work;
            _running.Cancel();
            _running = null;
            _report = new(RouterState.Off);
            Task before = _work;
            return _work = Task.Run(() => CloseAsync(before));
        }
    }

    private async Task KeepAsync(Task before, Given[] ports, string name, CancellationToken ct)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                Say(await OpenAsync(ports, name, ct), ct);
                await Task.Delay(_report.State == RouterState.Open ? Renewal : Retry, ct);
            }
        }
        catch (OperationCanceledException) { /* the server closes */ }
    }

    private async Task<RouterReport> OpenAsync(Given[] ports, string name, CancellationToken ct)
    {
        try
        {
            IReadOnlyList<NetworkWay> ways = Ways!();
            if (ways.FirstOrDefault(w => NetworkWay.KindOf(w.Local) == AddressKind.Public) is { } direct) return new(RouterState.NotNeeded, Local: direct.Local, Outside: direct.Local);
            // The same router, if this PC still has the same address in its network.
            if (_router is { } known && ways.Any(w => w.Local.Equals(known.Way.Local) && w.Router.Equals(known.Way.Router)) && await AskAsync(known, ports, name, ct) is { } again) return again;
            RouterReport? problem = null;
            foreach (NetworkWay way in ways)
            {
                Forget();
                if ((_router = await RouterFinder.FindAsync(way, Patience, ct)) is null || await AskAsync(_router, ports, name, ct) is not { } said) continue;
                if (said.State == RouterState.Open) return said;
                problem ??= said;
            }
            return problem ?? (ways.Count == 0 ? new(RouterState.NoNetwork) : new(RouterState.NoRouter, Local: ways[0].Local, Router: ways[0].Router));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested) { return new(RouterState.NoNetwork, ex.Message); }
    }

    /// <summary>Null when that router does not answer any more.</summary>
    private async Task<RouterReport?> AskAsync(RouterControl router, Given[] ports, string name, CancellationToken ct)
    {
        try
        {
            IPAddress? outside = await router.OutsideAsync(ct);
            RouterReport Said(RouterState state, string detail = "") => new(state, detail, router.Way.Local, router.Way.Router, outside);
            foreach (Given port in ports)
                if (await OpenOneAsync(router, port, name, ct) is { } problem) return Said(problem.State, problem.Detail);
            return Said(RouterState.Open);
        }
        catch (HttpRequestException) { return null; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
    }

    private async Task<(RouterState State, string Detail)?> OpenOneAsync(RouterControl router, Given port, string name, CancellationToken ct)
    {
        string local = $"{router.Way.Local}", label = $"{port.Protocol} {port.Port}";
        RouterReply there = await router.FindAsync(port.Protocol, port.Port, ct);
        bool ours = there["NewPortMappingDescription"] == name;
        if (there.Ok && there["NewInternalClient"].Length > 0 && there["NewEnabled"].ToLowerInvariant() is not ("0" or "false"))
        {
            bool here = there["NewInternalClient"] == local && there["NewInternalPort"] == $"{port.Port}";
            if (!ours) _mine.Remove(port);
            if (!ours) return here ? null : (RouterState.Taken, $"{label} > {there["NewInternalClient"]}");  // the one that the owner gave by hand stays when the server closes
            if (!here) await router.RemoveAsync(port.Protocol, port.Port, ct);  // of this server, when its PC had another address
        }

        // From here to knowing what it answered nobody cuts it, not even the server that closes: a port that was opened and is not in the list would stay open.
        ct.ThrowIfCancellationRequested();
        RouterReply added = await router.AddAsync(port.Protocol, port.Port, name, LeaseSeconds, CancellationToken.None);
        if (added.Code == AlreadyThere && ours)
        {
            await router.RemoveAsync(port.Protocol, port.Port, CancellationToken.None);
            added = await router.AddAsync(port.Protocol, port.Port, name, LeaseSeconds, CancellationToken.None);
        }
        if (added.Code is OnlyForever or WrongArguments) added = await router.AddAsync(port.Protocol, port.Port, name, 0, CancellationToken.None);
        if (!added.Ok) return (RouterState.Refused, $"{label}: {added.Code} {added.Words}");
        if (!_mine.Contains(port)) _mine.Add(port);

        RouterReply now = await router.FindAsync(port.Protocol, port.Port, ct);
        if (now.Code == NothingThere) return (RouterState.Refused, $"{label}: {now.Code} {now.Words}");  // it said yes and did nothing
        if (now.Ok && now["NewInternalClient"] is { Length: > 0 } who && who != local)
        {
            _mine.Remove(port);
            return (RouterState.Taken, $"{label} > {who}");
        }
        return null;
    }

    private async Task CloseAsync(Task before)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            foreach (Given port in _mine) await _router!.RemoveAsync(port.Protocol, port.Port, CancellationToken.None);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { /* the router forgets it by itself in an hour */ }
        Forget();
    }

    private void Forget()
    {
        _mine.Clear();
        _router?.Dispose();
        _router = null;
    }

    private void Say(RouterReport report, CancellationToken ct)
    {
        lock (_gate)
        {
            if (ct.IsCancellationRequested || _report == report) return;
            _report = report;
        }
        Changed?.Invoke(report);
    }

    public void Dispose() => _ = StopAsync();
}
