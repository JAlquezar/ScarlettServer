using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Delivery by turns: the movements wait a few milliseconds and leave together, instead of one datagram each.</summary>
public sealed partial class ScarlettUdpRelay
{
    private const int TurnMs = 12;
    private readonly DeliveryPacer _pacer = new();
    private volatile bool _batching;
    private Snet2Cipher _cipher;
    private long _turns, _turnDatagrams;

    /// <summary>Takes effect at once, also with players inside.</summary>
    public bool Batching
    {
        get => _batching;
        set
        {
            if (_batching == value) return;
            _batching = value;
            // Nobody repeats the details that were waiting, so they leave before going back to sending everything at once.
            if (!value && _udp is { } udp && _snet2 is { } transport) DeliverTurn(transport, new UdpSnet2Sink(udp, this));
            _pacer.Clear();
        }
    }

    /// <summary>What the server uses with the players that also have it.</summary>
    public Snet2Cipher Cipher
    {
        get => _cipher;
        set
        {
            _cipher = value;
            if (_snet2 is { } transport) transport.PreferredCipher = value;
        }
    }

    private async Task DeliveryLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(TurnMs));
        FineTicks? ticks = null;
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (_batching == ticks is null)
                {
                    ticks?.Dispose();
                    ticks = _batching ? new FineTicks() : null;
                }
                if (!_batching || _udp is not { } udp || _snet2 is not { } transport) continue;
                try { DeliverTurn(transport, new UdpSnet2Sink(udp, this)); }
                catch (Exception ex) { LogHandlerError(ex); }
            }
        }
        catch (OperationCanceledException) { /* the relay stops */ }
        finally { ticks?.Dispose(); }
    }

    private void DeliverTurn(Snet2ServerTransport transport, UdpSnet2Sink sink)
    {
        double scope = _worldSync?.ScopeRadiusMeters ?? 350.0;
        long nowMs = Environment.TickCount64;
        _pacer.BeginTurn();
        Interlocked.Increment(ref _turns);
        foreach (Snet2ServerSession session in transport.GetAllSessions())
        {
            List<Snet2Tlv> turn = _pacer.TakeTurn(session.PlayerId, session.BucketId, scope, _saving && session.NegotiatedCaps.HasFlag(Snet2Caps.ShortMotion));
            // Without its card a short movement says nothing, so they travel in the lane where nothing is lost.
            foreach (Snet2Tlv card in turn.Where(t => t.Tag == (byte)Snet2Tag.PlayerCard)) transport.SendReliableToSession(session, sink, card.Tag, card.Payload, nowMs);
            turn.RemoveAll(t => t.Tag == (byte)Snet2Tag.PlayerCard);
            foreach (List<Snet2Tlv> packet in Snet2Wire.SplitByDatagram(turn))
            {
                transport.SendToSession(session, sink, packet, nowMs, critical: false);
                Interlocked.Increment(ref _turnDatagrams);
            }
        }
    }

    private string FormatDelivery() => _batching
        ? $"batch=on turns={Interlocked.Read(ref _turns)} turnPackets={Interlocked.Read(ref _turnDatagrams)} postponed={_pacer.Postponed} {FormatSaving()}"
        : "batch=off";
}
