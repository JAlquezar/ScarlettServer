using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

public sealed partial class ScarlettUdpRelay
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _voiceMuted = new(StringComparer.OrdinalIgnoreCase);

    public VoiceBlockStore? VoiceBlocks { get; set; }

    public void MuteVoice(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return;

        string id = playerId.Trim();
        _voiceMuted[id] = DateTimeOffset.UtcNow;
        Line?.Invoke($"[voice] Muted {id}");
        NotifyVoiceMuteState(id, muted: true);
    }

    public bool UnmuteVoice(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return false;

        string id = playerId.Trim();
        bool removed = _voiceMuted.TryRemove(id, out _);
        if (removed)
        {
            Line?.Invoke($"[voice] Unmuted {id}");
            NotifyVoiceMuteState(id, muted: false);
        }
        return removed;
    }

    public bool IsVoiceMuted(string? playerId) =>
        !string.IsNullOrWhiteSpace(playerId) && _voiceMuted.ContainsKey(playerId.Trim());

    public IReadOnlyList<string> GetMutedVoicePlayers() =>
        _voiceMuted.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    private void NotifyVoiceMuteState(string playerId, bool muted)
    {
        if (!IsRunning || _udp is null)
            return;

        PeerEntry? peer = FindPeerByPlayerId(playerId);
        if (peer is null)
            return;

        if (muted)
            peer.LastMuteNotifyUtc = DateTimeOffset.UtcNow;

        byte[] pkt = Encoding.UTF8.GetBytes(muted ? "VOICEMUTE:1" : "VOICEMUTE:0");
        try
        {
            _ = _udp.SendAsync(pkt, peer.EndPoint);
            Interlocked.Increment(ref _packetsForwarded);
        }
        catch
        {
            // Ignore transient peer send error.
        }
    }

    private async Task HandleVoicePacketAsync(
        UdpClient udp,
        string senderKey,
        string payload,
        byte[] buffer,
        CancellationToken ct)
    {
        if (_worldSync is { VoiceEnabled: false })
            return;

        if (!_peers.TryGetValue(senderKey, out PeerEntry? sender))
            return;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        sender.LastSeenUtc = now;

        string senderId = !string.IsNullOrWhiteSpace(sender.PlayerId) ? sender.PlayerId : "";
        if (string.IsNullOrEmpty(senderId))
        {
            int pipe = payload.IndexOf('|');
            if (pipe > 0)
            {
                senderId = payload[..pipe].Trim();
                sender.PlayerId = senderId;
            }
        }
        if (string.IsNullOrEmpty(senderId))
            return;

        if (IsVoiceMuted(senderId))
        {
            if ((now - sender.LastMuteNotifyUtc).TotalSeconds >= 5.0)
            {
                sender.LastMuteNotifyUtc = now;
                await SendPacketSafeAsync(udp, sender.EndPoint, Encoding.UTF8.GetBytes("VOICEMUTE:1"), ct);
            }
            return;
        }

        if (!ConsumeWindowQuota(ref sender.VoiceWindowStartUtc, ref sender.VoicePacketsInWindow, now, 60))
            return;

        // VOICE:<senderId>|<seq>|<channel>|<b64>
        if (buffer.Length > 1024)
            return;

        string[] parts = payload.Split('|', 4);
        if (parts.Length < 4 || string.IsNullOrWhiteSpace(parts[3]))
            return;

        int channel = int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ch) ? ch : 0;
        double range = (_worldSync?.VoiceProximityMeters ?? 35.0) + 12.0;
        double rangeSq = range * range;

        foreach (var kv in _peers)
        {
            if (kv.Key == senderKey)
                continue;

            PeerEntry target = kv.Value;
            if (target.BucketId != sender.BucketId)
                continue;
            if (VoiceBlocks is not null && VoiceBlocks.IsBlocked(target.PlayerId, senderId))
                continue;
            if (channel == 0 && sender.HasPos && target.HasPos && DistanceSq(sender, target) > rangeSq)
                continue;

            await DeliverPeerDatagramAsync(udp, target, buffer, ct);
        }
    }

    private Task RelaySnet2VoiceAsync(
        UdpClient udp, UdpSnet2Sink sink, PeerEntry sender, Snet2VoiceFrame vf, long nowMs, CancellationToken ct)
    {
        if (_worldSync is { VoiceEnabled: false } || _snet2 is null)
            return Task.CompletedTask;

        string senderId = !string.IsNullOrWhiteSpace(sender.PlayerId) ? sender.PlayerId : vf.SenderId;
        if (string.IsNullOrWhiteSpace(senderId) || vf.Payload is null || vf.Payload.Length == 0 || vf.Payload.Length > 512)
            return Task.CompletedTask;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (IsVoiceMuted(senderId))
        {
            if ((now - sender.LastMuteNotifyUtc).TotalSeconds >= 5.0)
            {
                sender.LastMuteNotifyUtc = now;
                if (_snet2.TryGetSessionByPlayerId(senderId, out Snet2ServerSession? ss) && ss is not null)
                    _snet2.SendToSession(ss, sink, [new Snet2Tlv((byte)Snet2Tag.LegacyTextTunnel, Encoding.UTF8.GetBytes("VOICEMUTE:1"))], nowMs, critical: false);
            }
            return Task.CompletedTask;
        }

        if (!ConsumeWindowQuota(ref sender.VoiceWindowStartUtc, ref sender.VoicePacketsInWindow, now, 60))
            return Task.CompletedTask;

        vf = vf with { SenderId = senderId };
        byte[] enc = Snet2NodeCodecs.EncodeVoiceFrame(vf);
        var tlvs = new[] { new Snet2Tlv((byte)Snet2Tag.VoiceOpusFrame, enc) };

        double range = (_worldSync?.VoiceProximityMeters ?? 35.0) + 12.0;
        double rangeSq = range * range;

        foreach (Snet2ServerSession target in _snet2.GetAllSessions())
        {
            if (string.Equals(target.PlayerId, senderId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (target.BucketId != sender.BucketId)
                continue;
            if (VoiceBlocks is not null && VoiceBlocks.IsBlocked(target.PlayerId, senderId))
                continue;

            if (vf.Channel == 0 && sender.HasPos &&
                _peers.TryGetValue(target.EndPoint.ToString(), out PeerEntry? tp) &&
                tp.HasPos && DistanceSq(sender, tp) > rangeSq)
            {
                continue;
            }

            _snet2.SendToSession(target, sink, tlvs, nowMs, critical: false);
        }

        return Task.CompletedTask;
    }
}
