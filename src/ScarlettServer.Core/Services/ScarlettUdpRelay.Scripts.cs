using System.Net.Sockets;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Who runs the scripts. Everything arrives from the thread of the relay.</summary>
public interface IScriptChannelHandler
{
    /// <summary>A player is here, also when the client cannot run scripts. Returns the number of the player.</summary>
    ushort PlayerSeen(string playerId, string name);
    /// <summary>The client accepted: from now on it can be told things. It knows nothing yet.</summary>
    void ChannelOpened(string playerId);
    void MessageArrived(string playerId, ScriptMessage message);
    void PlayerGone(string playerId, RelayPlayer? last);
    /// <summary>A line for the chat. False when nobody decides about it, and it goes straight to the others.</summary>
    bool ChatSaid(string playerId, string text, bool echo) => false;
    /// <summary>The police of the game gives this player other stars than before.</summary>
    void StarsSeen(string playerId, int stars) { }
    /// <summary>A player has died, and which other one did it, if it was one.</summary>
    void PlayerDied(string playerId, string? killerId) { }
    /// <summary>A player has hit another one, and it counts.</summary>
    void PlayerHurt(string playerId, string byId) { }
    /// <summary>What this player sees while the game loads, or null.</summary>
    Snet2LoadScreen? LoadScreenFor(string playerId, string name) => null;
}

/// <summary>What the scripts may know about a player.</summary>
public sealed record RelayPlayer(string PlayerId, string Name, double X, double Y, double Z, int Bucket, int PingMs, string Address, uint VehicleNetId, int Seat, int SilentMs = 0, double Heading = 0, int Health = 0, int Armour = 0, uint WeaponHash = 0, int Stars = 0);

/// <summary>The script channel. While nobody handles scripts, nothing of this is sent.</summary>
public sealed partial class ScarlettUdpRelay
{
    private const int MaxClientMessage = 64 << 10;

    private sealed class ScriptPeer
    {
        public uint Accepted, Begun;
        public Snet2ScriptWire.Assembler Parts = new(MaxClientMessage);
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ScriptPeer> _scriptPeers = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _scriptGate = new();
    private volatile IScriptChannelHandler? _scripts;
    private uint _scriptGeneration = (uint)Random.Shared.Next(1, int.MaxValue);

    /// <summary>Takes effect at once, also with players inside. Null: the clients stop their scripts.</summary>
    public void SetScripts(IScriptChannelHandler? handler)
    {
        lock (_scriptGate)
        {
            if (ReferenceEquals(_scripts, handler)) return;
            _scripts = handler;
            _scriptGeneration++;
            _scriptPeers.Clear();
            _voiceRoutes.Clear();
            _radios.Clear();
            _calls.Clear();
            foreach (PeerEntry peer in _peers.Values) if (peer.IsSnet2) OfferScripts(peer, alsoOff: true);
        }
    }

    /// <summary>With the scripts off a client that connects is told nothing: only the ones that had them running hear about it.</summary>
    private void OfferScripts(PeerEntry peer, bool alsoOff = false)
    {
        if (_scripts is null && !alsoOff) return;
        lock (_scriptGate)
        {
            // Whoever is put out leaves the list first, and waits at this gate to be forgotten: nobody is announced after it.
            if (!_peers.TryGetValue(peer.Key, out PeerEntry? still) || !ReferenceEquals(still, peer)) return;
            _scriptPeers.TryRemove(peer.PlayerId, out _);
            ushort number = _scripts?.PlayerSeen(peer.PlayerId, peer.DisplayName) ?? 0;
            _numbers[peer.PlayerId] = number;
            if (_snet2 is null || _udp is null || !_snet2.TryGetSessionByPlayerId(peer.PlayerId, out Snet2ServerSession? sess) || sess is null) return;
            _snet2.SendReliableToSession(sess, new UdpSnet2Sink(_udp, this), (byte)Snet2Tag.ScriptHello,
                Snet2ScriptWire.EncodeHello(new Snet2ScriptHello(_scripts is not null, _scriptGeneration, number)), Environment.TickCount64);
            // Only to somebody who arrives: with players inside, nothing covers their game.
            if (alsoOff || _scripts?.LoadScreenFor(peer.PlayerId, peer.DisplayName) is not { } screen) return;
            foreach (byte[] part in Snet2ScriptWire.Split(Snet2LoadScreenWire.Encode(screen)))
                _snet2.SendReliableToSession(sess, new UdpSnet2Sink(_udp, this), (byte)Snet2Tag.LoadScreen, part, Environment.TickCount64);
        }
    }

    private void HandleScriptMessage(PeerEntry peer, Snet2Tlv tlv)
    {
        IScriptChannelHandler? handler = _scripts;
        if (handler is null) return;
        if ((Snet2Tag)tlv.Tag == Snet2Tag.ScriptHello)
        {
            if (!Snet2ScriptWire.TryDecodeHello(tlv.Payload, out Snet2ScriptHello answer) || !answer.On) return;
            lock (_scriptGate)
            {
                if (answer.Generation != _scriptGeneration || !_scriptPeers.TryAdd(peer.PlayerId, new ScriptPeer { Accepted = answer.Generation })) return;
            }
            SendScript(peer.PlayerId, Snet2ScriptWire.Encode(new ScriptMessage(ScriptMessageKind.Begin, Number: answer.Generation)));
            handler.ChannelOpened(peer.PlayerId);
            return;
        }

        if (!_scriptPeers.TryGetValue(peer.PlayerId, out ScriptPeer? state) || state.Parts.Add(tlv.Payload) is not { } whole
            || !Snet2ScriptWire.TryDecode(whole, out ScriptMessage message)) return;
        if (message.Kind == ScriptMessageKind.Begin) state.Begun = message.Number;
        else if (state.Begun != state.Accepted) return;
        else if (message.Kind == ScriptMessageKind.ClientEvent && message.Name == ChatEvent) HandleChat(peer, FirstText(message.Data), echo: true);
        else if (message.Kind == ScriptMessageKind.ClientEvent && message.Name == VoiceRoute.Event) SetVoiceRoute(peer.PlayerId, message.Data);
        else handler.MessageArrived(peer.PlayerId, message);
    }

    /// <summary>False when the client does not run scripts, or left.</summary>
    public bool SendScript(string playerId, byte[] message)
    {
        if (!_scriptPeers.ContainsKey(playerId) || _snet2 is not { } transport || _udp is not { } udp
            || !transport.TryGetSessionByPlayerId(playerId, out Snet2ServerSession? sess) || sess is null) return false;
        lock (sess.Lane1)  // the parts of two messages must not mix
        {
            foreach (byte[] part in Snet2ScriptWire.Split(message)) sess.Lane1.EnqueueSend((byte)Snet2Tag.ScriptPart, part);
        }
        transport.FlushScripts(sess, new UdpSnet2Sink(udp, this), Environment.TickCount64);
        return true;
    }

    /// <summary>Zero when the registry is off or has no room.</summary>
    public uint CreateScriptEntity(string resource, Snet2EntityKind kind, ulong model, double x, double y, double z, double yaw, int bucket, bool parked = false)
    {
        uint id = 0;
        RunEntities(now =>
        {
            (id, EntityOutboundBatch batch) = _entities.CreateScripted(resource, kind, model, x, y, z, yaw, bucket, now, parked);
            return batch;
        });
        return id;
    }

    public bool DeleteScriptEntity(uint netId)
    {
        bool there = _entities.TryGet(netId, out _);
        if (there) RunEntities(_ => _entities.Remove(netId));
        return there;
    }

    public void DeleteScriptEntities(string resource) => RunEntities(_ => _entities.RemoveAllOf(resource));

    private void ForgetScriptPeer(PeerEntry gone)
    {
        _scriptPeers.TryRemove(gone.PlayerId, out _);
        ForgetLines(gone.PlayerId);
        lock (_scriptGate) _scripts?.PlayerGone(gone.PlayerId, Describe(gone));
    }

    public RelayPlayer? FindPlayer(string playerId) => _peers.TryGetValue(Snet2ServerSession.PeerKeyOf(playerId), out PeerEntry? p) ? Describe(p) : null;

    private RelayPlayer Describe(PeerEntry p)
    {
        int ping = _snet2 is not null && _snet2.TryGetSessionByPlayerId(p.PlayerId, out Snet2ServerSession? s) && s is not null ? (int)Math.Round(s.Lane0.SrttMs) : 0;
        return new RelayPlayer(p.PlayerId, p.DisplayName, p.X, p.Y, p.Z, p.BucketId, ping, p.EndPoint.Address.ToString(), p.VehicleNetId, p.Seat,
            (int)Math.Clamp((DateTimeOffset.UtcNow - p.LastSeenUtc).TotalMilliseconds, 0, int.MaxValue), p.Heading, p.Health, p.Armour, p.WeaponHash, p.WantedLevel);
    }
}
