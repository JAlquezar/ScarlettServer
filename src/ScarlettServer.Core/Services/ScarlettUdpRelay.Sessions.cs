using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Passage;
using ScarlettServer.Services.Ports;
using ScarlettServer.Services.Security;

namespace ScarlettServer.Services;

/// <summary>Who may use the relay, for how long, and how a player is removed from it.</summary>
public sealed partial class ScarlettUdpRelay
{
    private readonly ConcurrentDictionary<string, int> _baseBuckets = new(StringComparer.OrdinalIgnoreCase);
    private UdpTrafficGuard _guard = new();
    private ISnet2SessionAuthority? _authority;
    private long _lastHandlerErrorLogMs;

    /// <summary>Sessions created by the join step. While null nobody can use the relay.</summary>
    public ISnet2SessionAuthority? Authority
    {
        get => _authority;
        set
        {
            _authority = value;
            if (_snet2 is not null) _snet2.Authority = value;
        }
    }

    /// <summary>Accepts the old unencrypted protocol. Off by default: it has no key proof.</summary>
    public bool AllowLegacyText { get; set; }

    /// <summary>A player is gone from the relay for any reason. Arguments: player id and display name.</summary>
    public event Action<string, string>? PlayerLeft;

    public long PacketsDroppedByLimits => _guard.Dropped + (_snet2 is null ? 0 : Interlocked.Read(ref _snet2.RateLimited));

    /// <summary>Closes every UDP presence of a player. It stops sending and receiving at once.</summary>
    public bool DisconnectPlayer(string playerId, string reason)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return false;
        string id = playerId.Trim();
        bool closed = false;
        if (_snet2 is not null && _snet2.TryGetSessionByPlayerId(id, out Snet2ServerSession? sess) && sess is not null)
            closed = _snet2.CloseSession(sess);

        foreach (var kv in _peers)
        {
            if (string.Equals(kv.Value.PlayerId, id, StringComparison.OrdinalIgnoreCase) && _peers.TryRemove(kv.Key, out PeerEntry? gone))
            {
                ForgetPeer(gone);
                closed = true;
            }
        }
        if (closed) Line?.Invoke($"[udp-relay] {id} disconnected: {reason}");
        return closed;
    }

    private void ForgetPeer(PeerEntry gone)
    {
        foreach (PeerEntry other in _peers.Values) other.LastFarSyncSent.TryRemove(gone.Key, out _);
        if (_peers.Values.Any(p => string.Equals(p.PlayerId, gone.PlayerId, StringComparison.OrdinalIgnoreCase)))
            return;
        RemoveCachedOutfitIfOrphaned(gone.PlayerId);
        AntiCheat.RemovePlayer(gone.PlayerId);
        LagComp.RemovePlayer(gone.PlayerId);
        Recorder.Forget(gone.PlayerId);
        _worldSync?.RemoveEntity(gone.PlayerId);
        if (string.IsNullOrWhiteSpace(gone.PlayerId)) return;
        _baseBuckets.TryRemove(gone.PlayerId, out _);  // the script that took them there no longer knows them when they come back
        ForgetEntityPeer(gone.PlayerId);
        ForgetScriptPeer(gone);
        ForgetLivePeer(gone.PlayerId);
        _pacer.Forget(gone.PlayerId);
        ForgetSaving(gone.PlayerId, left: true);
        _hidden.TryRemove(gone.PlayerId, out _);

        // Without this the others keep the ped standing there until their own timeout.
        BroadcastRaw(FormatPeerLeft(gone.PlayerId), reliable: true);
        PlayerLeft?.Invoke(gone.PlayerId, gone.DisplayName);
    }

    /// <summary>Tells the clients to remove a player now. Same text as <c>ParsePeerLeft</c> in SessionRules.h.</summary>
    public static string FormatPeerLeft(string playerId) => $"PEERLEFT:{playerId}";

    private void SweepSessions()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        ISnet2SessionAuthority? authority = _authority;
        if (_snet2 is not null)
        {
            foreach (Snet2ServerSession gone in _snet2.RemoveStaleSessions(TimeSpan.FromSeconds(60), now))
                DisconnectPlayer(gone.PlayerId, "timeout");
            foreach (Snet2ServerSession sess in _snet2.GetAllSessions())
            {
                bool recentlyActive = now - sess.LastSeenUtc < TimeSpan.FromSeconds(15);
                if (authority is null || !authority.IsActive(sess.SessionToken, recentlyActive))
                    DisconnectPlayer(sess.PlayerId, "session ended");
                else if (sess.Lane0.IsBacklogged || sess.Lane1.IsBacklogged)
                    DisconnectPlayer(sess.PlayerId, "not acknowledging data");
            }
        }

        foreach (var kv in _peers)
        {
            PeerEntry p = kv.Value;
            bool valid = p.IsSnet2
                ? _snet2 is not null && _snet2.TryGetSessionByPlayerId(p.PlayerId, out _)
                : AllowLegacyText && authority is not null && authority.IsActive(p.SessionToken, now - p.LastSeenUtc < TimeSpan.FromSeconds(15));
            if (!valid && _peers.TryRemove(kv.Key, out PeerEntry? gone)) ForgetPeer(gone);
        }
    }

    private async Task HandleDatagramAsync(UdpClient udp, IPEndPoint remote, byte[] data, CancellationToken ct)
    {
        bool snet2 = Snet2Wire.IsSnet2Packet(data);
        bool handshake = snet2
            ? data[2] is (byte)Snet2PacketKind.ClientHello or (byte)Snet2PacketKind.ClientAuth
            : data.AsSpan().StartsWith("HELLO:"u8) || PassageWire.IsHello(data);
        if (!_guard.TryAccept(remote.Address, data.Length, handshake, Environment.TickCount64))
            return;
        if (PassageWire.IsPassage(data))
        {
            _passage?.Receive(remote, data);
            return;
        }
        if (Meet.Stun.IsAnswer(data))
        {
            _stun?.Take(data);
            return;
        }
        if (UdpProbe.IsProbe(data))
        {
            await AnswerProbeAsync(udp, remote, data, ct);
            return;
        }

        if (snet2)
        {
            await HandleSnet2DatagramAsync(udp, remote, data, ct);
            return;
        }
        if (!AllowLegacyText)
            return;

        string key = remote.ToString();
        if (handshake)
            await HandleLegacyHelloAsync(udp, key, remote, Encoding.UTF8.GetString(data, 6, data.Length - 6).Trim(), ct);
        else if (_peers.TryGetValue(key, out PeerEntry? sender))
            await DispatchPeerTextAsync(udp, sender, data, ct);
    }

    private async Task HandleLegacyHelloAsync(UdpClient udp, string key, IPEndPoint remote, string token, CancellationToken ct)
    {
        // A session bound to a key can only be used through the encrypted handshake.
        if (_authority is null || !_authority.TryFindByToken(token, out Snet2SessionGrant? grant) || grant.HasKey)
            return;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        foreach (var kv in _peers)
        {
            if (kv.Key == key || !string.Equals(kv.Value.PlayerId, grant.PlayerId, StringComparison.OrdinalIgnoreCase)) continue;
            if (now - kv.Value.LastSeenUtc < TimeSpan.FromSeconds(5)) return; // no proof of identity: never evict a live player
            _peers.TryRemove(kv.Key, out _);
        }

        if (_peers.TryGetValue(key, out PeerEntry? known) && known.PlayerId == grant.PlayerId)
            known.LastSeenUtc = now;
        else
        {
            _peers[key] = new PeerEntry
            {
                Key = key, EndPoint = remote, SessionToken = token, PlayerId = grant.PlayerId, DisplayName = grant.Username,
                BucketId = BaseBucketOf(grant.PlayerId),
            };
            Line?.Invoke($"[udp-relay] unencrypted peer registered: {grant.PlayerId}");
        }
        await SendPacketSafeAsync(udp, remote, Encoding.UTF8.GetBytes($"WELCOME:{_peers.Count}"), ct);
        await SendCachedOutfitsToPeerAsync(udp, remote, ct);
    }

    /// <summary>One failure in a loop must not end it without a word. While stopping, it is only the socket that closes.</summary>
    private void LogLoopError(Exception ex, CancellationToken ct)
    {
        if (!ct.IsCancellationRequested) LogHandlerError(ex);
    }

    private void LogHandlerError(Exception ex)
    {
        long now = Environment.TickCount64;
        if (now - _lastHandlerErrorLogMs < 1000) return;
        _lastHandlerErrorLogMs = now;
        Line?.Invoke($"[udp-relay] packet discarded: {ex.GetType().Name}: {ex.Message}");
    }

    private int BaseBucketOf(string playerId) => _baseBuckets.TryGetValue(playerId, out int b) ? b : 0;
}
