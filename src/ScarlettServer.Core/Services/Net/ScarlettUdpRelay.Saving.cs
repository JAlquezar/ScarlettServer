using System.Collections.Concurrent;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Saying the same with fewer bytes: short movements, silence of whoever stands still, clothes once, and as much as each line takes.</summary>
public sealed partial class ScarlettUdpRelay
{
    private const double LooksMeters = 450;
    private const int LooksEveryMs = 250;

    private readonly AppearanceBook _looks = new(), _dents = new(long.MaxValue);
    private readonly ConcurrentDictionary<string, LinkBudget> _budgets = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _saving = true;
    private long _nextLooksMs;

    /// <summary>Takes effect at once, also with players inside.</summary>
    public bool Saving
    {
        get => _saving;
        set
        {
            if (_saving == value) return;
            _saving = value;
            if (value) return;
            foreach (string id in _budgets.Keys) _pacer.SetBudget(id, 0);
            _budgets.Clear();
        }
    }

    private void OfferMove(PeerEntry sender, Snet2MovementNode mv, byte[] encoded)
    {
        if (!_saving)
        {
            _pacer.OfferMovement(mv.PlayerId, SeenIn(sender), mv.X, mv.Y, mv.Z, mv.Sequence, encoded);
            return;
        }
        LivePlayerCard card = new(_slots.Of(sender.PlayerId), sender.PlayerId, sender.Card.Revision, sender.DisplayName, mv.PedModel, mv.VehModel != 0 ? mv.VehModel : sender.Card.VehModel);
        if (card != sender.Card || card.Revision == 0)
        {
            sender.Card = card with { Revision = (byte)(card.Revision % 255 + 1) };
            sender.CardBytes = Snet2LiveWire.Encode(sender.Card);
        }
        bool still = sender.LastMove is { } last && Snet2Motion.IsStill(last, mv);
        if (!still) sender.LastMove = mv;
        byte[] brief = Snet2Motion.Encode(mv, sender.Card.Slot, sender.Card.Revision);
        _pacer.OfferMovement(mv.PlayerId, SeenIn(sender), mv.X, mv.Y, mv.Z, mv.Sequence, encoded, new ShortMove(brief, sender.Card.Revision, sender.CardBytes), still);
    }

    private void HearLink(PeerEntry peer, LinkReport report, long nowMs)
    {
        if (_snet2?.TryGetSessionByPlayerId(peer.PlayerId, out Snet2ServerSession? session) == true && session is not null)
        {
            session.Lane0.NoteLoss(report.LossPermille, nowMs);
            session.Lane1.NoteLoss(report.LossPermille, nowMs);
        }
        if (!_saving || !_batching) return;
        LinkBudget budget = _budgets.GetOrAdd(peer.PlayerId, _ => new LinkBudget(_pacer.BytesPerSecond));
        _pacer.SetBudget(peer.PlayerId, budget.Hear(report, _pacer.TakeWaited(peer.PlayerId), nowMs));
        peer.Link = report;
    }

    private static bool IsNear(PeerEntry one, PeerEntry other) =>
        !one.HasPos || !other.HasPos || DistanceSq(one, other) <= LooksMeters * LooksMeters;

    /// <summary>The clothes, and the dents of the car, that somebody near still does not know.</summary>
    private void PumpLooks(long nowMs)
    {
        if (nowMs < _nextLooksMs || _snet2 is not { } transport || _udp is not { } udp) return;
        _nextLooksMs = nowMs + LooksEveryMs;
        PeerEntry[] all = _peers.Values.Where(p => p.IsSnet2 && p.PlayerId.Length > 0).ToArray();
        var sink = new UdpSnet2Sink(udp, this);
        foreach (PeerEntry me in all)
        {
            if (!transport.TryGetSessionByPlayerId(me.PlayerId, out Snet2ServerSession? sess) || sess is null) continue;
            PeerEntry[] near = all.Where(o => o.BucketId == me.BucketId && IsNear(o, me)).ToArray();
            foreach (byte[] look in _looks.Missing(me.PlayerId, near.Select(o => o.PlayerId), nowMs))
                transport.SendReliableToSession(sess, sink, (byte)Snet2Tag.NodeAppearance, look, nowMs);
            // Only of the car that it is in: of another one it would be put on the wrong car.
            foreach (byte[] dents in _dents.Missing(me.PlayerId, near.Where(o => o.DentedNetId != 0 && o.DentedNetId == o.VehicleNetId).Select(o => o.PlayerId), nowMs))
                transport.SendReliableToSession(sess, sink, (byte)Snet2Tag.NodeVehicleDamage, dents, nowMs);
        }
    }

    private void ForgetSaving(string playerId, bool left)
    {
        _looks.Forget(playerId, left);
        _dents.Forget(playerId, left);
        _budgets.TryRemove(playerId, out _);
    }

    public string FormatSaving() => !_saving ? "save=off"
        : $"save=on tight={_budgets.Values.Count(b => b.BytesPerSecond < _pacer.BytesPerSecond)} wide={_budgets.Values.Count(b => b.BytesPerSecond > _pacer.BytesPerSecond)}";
}
