// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The benches and the chairs that the map already has. Each game finds them and sits its own player (ScriptWorldSeats.h of ScarlettLauncher); here
/// it is said whose each one is, so that two players do not sit in the same one.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of a player: {what they asked, true, where, dimension}, or {what they asked, false, why not}. Only the server writes it.</summary>
    public const string SeatKey = "scarlett:seat";
    public const string SeatAskedEvent = "scarlett:seatAsked";
    /// <summary>"off": nobody sits in them, and whoever is sitting gets up.</summary>
    public const string SeatsSetting = "scarlett_seats";
    private const double SeatReach = 18, SeatSame = 0.45;
    private const ulong SeatLookMs = 1000, SeatGapMs = 200;

    private sealed record Seated(double X, double Y, double Z, int Bucket);

    private readonly Dictionary<int, Seated> _seated = [];
    private readonly Dictionary<int, ulong> _seatAskedMs = [];
    private ulong _seatsLookedAt;

    private bool SeatsOn => !_convars.TryGetValue(SeatsSetting, out var v) || v.Value.Trim().ToLowerInvariant() is not ("off" or "false" or "0" or "no");

    private void SeatAsked(Member m, byte[] data)
    {
        long number;
        (double X, double Y, double Z) at = default;
        try
        {
            var r = new MpReader(data);
            int n = r.ReadArrayHeader();
            number = r.ReadInt();
            if (!r.ReadTruth()) { LeaveSeat(m.Number); return; }
            if (n != 3) return;
            at = r.ReadVector();
        }
        catch (FormatException) { return; }
        ulong now = Now;
        if (_seatAskedMs.TryGetValue(m.Number, out ulong last) && now < last + SeatGapMs) return;
        _seatAskedMs[m.Number] = now;
        LeaveSeat(m.Number);
        string bag = PlayerBag + m.Number.ToString(CultureInfo.InvariantCulture);
        RelayPlayer? p = SeenOf(m);
        string? no = !SeatsOn ? "off" : p is null || !double.IsFinite(at.X + at.Y + at.Z) || Away(p.X - at.X, p.Y - at.Y, p.Z - at.Z) > SeatReach ? "far" : p.Seat >= 0 ? "vehicle"
            : _seated.Values.Any(s => s.Bucket == p.Bucket && Away(s.X - at.X, s.Y - at.Y, s.Z - at.Z) < SeatSame) ? "taken" : null;
        if (no is not null) { BagSet(bag, SeatKey, new MpWriter().Array(3).Int(number).Bool(false).Text(no).ToArray(), replicated: true); return; }
        _seated[m.Number] = new Seated(at.X, at.Y, at.Z, p!.Bucket);
        BagSet(bag, SeatKey, new MpWriter().Array(4).Int(number).Bool(true).Vector(at.X, at.Y, at.Z).Int(p.Bucket).ToArray(), replicated: true);
    }

    private void LeaveSeat(int number)
    {
        if (!_seated.Remove(number)) return;
        string bag = PlayerBag + number.ToString(CultureInfo.InvariantCulture);
        if (_bags.ContainsKey(bag)) BagSet(bag, SeatKey, MpWriter.Nil.ToArray(), replicated: true);
    }

    private void EveryoneUp() { foreach (int number in _seated.Keys.ToArray()) LeaveSeat(number); }

    private void ForgetSeatOf(int number)
    {
        LeaveSeat(number);
        _seatAskedMs.Remove(number);
    }

    /// <summary>Whoever went away without saying it does not keep the seat. Gives when to look again.</summary>
    private ulong SeatsTurn()
    {
        if (_seated.Count == 0) return ulong.MaxValue;
        ulong now = Now;
        if (now < _seatsLookedAt + SeatLookMs) return _seatsLookedAt + SeatLookMs;
        _seatsLookedAt = now;
        foreach ((int number, Seated s) in _seated.ToArray())
            if (Numbered(number) is not { } m || SeenOf(m) is not { } p || p.Seat >= 0 || p.Bucket != s.Bucket || Away(p.X - s.X, p.Y - s.Y, p.Z - s.Z) > SeatReach) LeaveSeat(number);
        return now + SeatLookMs;
    }
}
