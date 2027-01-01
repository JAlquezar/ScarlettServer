using System.Net;
using System.Net.Sockets;
using ScarlettServer.Services.Meet;
using ScarlettServer.Services.Passage;

namespace ScarlettServer.Services;

/// <summary>The connections of the launcher by the port of the game. See <see cref="PassageHost"/>.</summary>
public sealed partial class ScarlettUdpRelay
{
    private PassageHost? _passage;
    private volatile bool _passageOn;
    private Stun? _stun;
    private readonly Dictionary<string, (IPEndPoint At, long Ms)> _stunFound = [];

    /// <summary>Where the web server of this program listens. It is the only thing that is reached by a passage.</summary>
    public int WebPort { get; set; }
    /// <summary>Null while the server is stopped.</summary>
    public PassageHost? Passage => _passage;

    public bool PassageOn
    {
        get => _passageOn;
        set { _passageOn = value; if (_passage is { } p) p.On = value; }
    }

    private void OpenPassage(Net.Snet2ServerTransport identity) =>
        _passage = new PassageHost(identity.ServerPublicKey.ToArray(), identity.SignAsServer, () => WebPort, SendFromHere) { On = _passageOn };

    /// <summary>It says goodbye, so before the port closes.</summary>
    private void ClosePassage()
    {
        _passage?.Dispose();
        _passage = null;
    }

    /// <summary>With which address the port of the game is seen from the Internet. Null when it is closed or nobody answers.</summary>
    public async Task<IPEndPoint?> AskOutsideAsync(string server, CancellationToken ct)
    {
        for (int i = 0; i < 20 && !IsRunning; i++) await Task.Delay(100, ct);  // the web server starts before the port of the game
        if (!IsRunning) return null;
        IPEndPoint? at;
        lock (_stunFound) at = _stunFound.TryGetValue(server, out var known) && Environment.TickCount64 - known.Ms < 600_000 ? known.At : null;
        if (at is null)
        {
            if ((at = await Stun.FindAsync(server, ct)) is null) return null;
            lock (_stunFound) _stunFound[server] = (at, Environment.TickCount64);
        }
        return await (_stun ??= new Stun(SendFromHere)).AskAsync(at, TimeSpan.FromSeconds(1.5), ct);
    }

    /// <summary>So that the router of this house lets that address in.</summary>
    public void SendOpener(IPEndPoint to) => SendFromHere(to, PassageWire.Opener);

    /// <summary>From the port of the game, without waiting. If the system has no room for it, it is one more packet that was lost.</summary>
    private void SendFromHere(IPEndPoint to, ReadOnlyMemory<byte> datagram)
    {
        if (_udp is not { } udp || IsCut(to)) return;
        try { By(udp, to).Client.SendTo(datagram.Span, SocketFlags.None, to); }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { /* it is sent again */ }
    }
}
