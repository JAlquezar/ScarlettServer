using System.Globalization;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Somebody that hangs from another player or from a vehicle: carried on the shoulder, led by the arm, in the boot. The server says who, from whom
/// and where, and each game does it with the bodies that it has (ScriptWorldBodies.h of ScarlettLauncher).
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of who is carried: {0 a player or 1 a thing, its number, bone, x, y, z, pitch, roll, yaw}. Only the server writes it.</summary>
    public const string TiedKey = "scarlett:tied";
    /// <summary>The same, written by their own game when one of its resources did it there, as the ones of FiveM do.</summary>
    public const string TiedOwnKey = "scarlett:tiedOwn";
    /// <summary>In the state of a player: the numbers of the weapons that they carry, in the hand or put away. Their game writes it.</summary>
    public const string WeaponsKey = "scarlett:weapons";
    private const int OnOneVehicle = 4, MostWeapons = 16;
    private const double TieReach = 10, TieApart = 25;
    private const ulong TieLookMs = 1000, TieApartMs = 4000;

    private sealed class Tied
    {
        public required string Resource { get; init; }
        public required bool Thing { get; init; }
        public required uint To { get; init; }
        public ulong ApartSince { get; set; }
    }

    private readonly Dictionary<int, Tied> _ties = [];
    private ulong _tiesLookedAt;

    private void DefineTies()
    {
        // (player, body or vehicle, bone, x, y, z, pitch, roll, yaw). True, or false and why.
        Define("ScarlettAttachPlayer", (ResourceVm vm, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            long to = a.ReadInt();
            string bone = a.End || a.NextIsNil ? NilIsZero(ref a).ToString(CultureInfo.InvariantCulture) : a.ReadAsText();
            double[] at = ReadPlace(ref a);
            string? no = WhyNotTie(m, to, bone, at);
            if (no is not null) return new MpWriter().Array(2).Bool(false).Text(no).ToArray();
            var tie = new Tied { Resource = vm.Name, Thing = to < PlayerPeds, To = (uint)(to >= PlayerPeds ? to - PlayerPeds : to) };
            _ties[m!.Number] = tie;
            MpWriter w = new MpWriter().Array(9).Int(tie.Thing ? 1 : 0).Int(tie.To).Text(bone);
            foreach (double one in at) w.Number(one);
            BagSet(PlayerBag + m.Number.ToString(CultureInfo.InvariantCulture), TiedKey, w.ToArray(), replicated: true);
            return MpWriter.One(true);
        });
        Define("ScarlettDetachPlayer", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m && Untie(m.Number, "released")));
        // The body or the vehicle that carries that player, or zero.
        Define("ScarlettGetPlayerCarrier", (ResourceVm _, ref MpReader a) =>
            MpWriter.One(PlayerAt(ref a) is { } m && _ties.GetValueOrDefault(m.Number) is { } t ? (t.Thing ? 0 : PlayerPeds) + t.To : 0L));
    }

    /// <summary>A place and a turn, as two vectors or as six numbers. What is missing is zero.</summary>
    private static double[] ReadPlace(ref MpReader a)
    {
        double[] at = new double[6];
        for (int i = 0; i < at.Length && !a.End;)
            if (i % 3 == 0 && IsVector(a)) { (at[i], at[i + 1], at[i + 2]) = a.ReadVector(); i += 3; }
            else at[i++] = a.NextIsNil ? NilIsZero(ref a) : a.ReadNumber();
        return at;
    }

    private string? WhyNotTie(Member? m, long to, string bone, double[] at)
    {
        if (m is null || SeenOf(m) is not { } who) return "no such player";
        foreach (double one in at) if (!double.IsFinite(one)) return "the place is not made of numbers";
        if (bone.Length > 64 || Away(at[0], at[1], at[2]) > WornReach) return "too far from the body";
        if (_ties.ContainsKey(m.Number)) return "already carried";
        if (_ties.Values.Any(t => !t.Thing && t.To == m.Number)) return "carries somebody";
        if (who.Seat >= 0) return "in a vehicle";
        double x, y, z;
        int bucket;
        if (to >= PlayerPeds)
        {
            if (Numbered(to - PlayerPeds) is not { } other || SeenOf(other) is not { } by) return "no such player";
            if (other == m) return "the same player";
            if (_ties.ContainsKey(other.Number)) return "the other one is carried";
            if (_ties.Values.Any(t => !t.Thing && t.To == other.Number)) return "the other one carries somebody";
            if (by.Seat >= 0) return "in a vehicle";
            (x, y, z, bucket) = (by.X, by.Y, by.Z, by.Bucket);
        }
        else
        {
            if (to <= 0 || _s.Entities?.Find((uint)to) is not { Kind: Snet2EntityKind.Vehicle } e) return "no such vehicle";
            if (_ties.Values.Count(t => t.Thing && t.To == e.NetId) >= OnOneVehicle) return "the vehicle is full";
            (x, y, z, bucket) = (e.X, e.Y, e.Z, e.Bucket);
        }
        return bucket != who.Bucket ? "in another dimension" : Away(who.X - x, who.Y - y, who.Z - z) > TieReach ? "too far away" : null;
    }

    /// <param name="why">For the resources: released, gone, vehicle, dimension, apart or stopped.</param>
    private bool Untie(int number, string why)
    {
        if (!_ties.Remove(number, out Tied? t)) return false;
        string bag = PlayerBag + number.ToString(CultureInfo.InvariantCulture);
        if (_bags.ContainsKey(bag)) BagSet(bag, TiedKey, [0xC0], replicated: true);
        Emit("scarlett:playerDetached", new MpWriter().Array(3).Int(number).Int((t.Thing ? 0 : PlayerPeds) + t.To).Text(why).ToArray());
        return true;
    }

    /// <summary>Lets go of who cannot be carried any more. Gives when to look again.</summary>
    private ulong TiesTurn()
    {
        if (_ties.Count == 0) return ulong.MaxValue;
        ulong now = Now;
        if (now < _tiesLookedAt + TieLookMs) return _tiesLookedAt + TieLookMs;
        _tiesLookedAt = now;
        foreach ((int number, Tied t) in _ties.ToArray())
        {
            string? why = null;
            if (Numbered(number) is not { } m || SeenOf(m) is not { } who) why = "gone";
            else if (who.Seat >= 0) why = "vehicle";
            else
            {
                (double X, double Y, double Z, int Bucket)? by = null;
                if (t.Thing) { if (_s.Entities?.Find(t.To) is { } e) by = (e.X, e.Y, e.Z, e.Bucket); }
                else if (Numbered(t.To) is { } other && SeenOf(other) is { } seen)
                {
                    by = (seen.X, seen.Y, seen.Z, seen.Bucket);
                    if (seen.Seat >= 0) why = "vehicle";
                }
                if (by is not { } at) why = "gone";
                else if (at.Bucket != who.Bucket) why = "dimension";
                else if (Away(at.X - who.X, at.Y - who.Y, at.Z - who.Z) <= TieApart) t.ApartSince = 0;
                else if (t.ApartSince == 0) t.ApartSince = now;
                else if (now - t.ApartSince >= TieApartMs) why ??= "apart";
            }
            if (why is not null) Untie(number, why);
        }
        return _ties.Count == 0 ? ulong.MaxValue : now + TieLookMs;
    }

    private void TiesWithout(string resource) { foreach (int number in _ties.Where(t => t.Value.Resource == resource).Select(t => t.Key).ToArray()) Untie(number, "stopped"); }

    /// <summary>A player who leaves, whether they were carried or carried somebody.</summary>
    private void ForgetTiesOf(int number)
    {
        foreach (int one in _ties.Where(t => t.Key == number || (!t.Value.Thing && t.Value.To == number)).Select(t => t.Key).ToArray()) Untie(one, "gone");
    }

    /// <summary>What a game says of its own player: the others act on it, so only what makes sense is passed on.</summary>
    private bool MaySay(Member m, string key, byte[] data)
    {
        if (key is not (HeldKey or TiedOwnKey or WeaponsKey)) return true;
        try
        {
            var a = new MpReader(data);
            if (a.NextIsNil) return true;
            if (key == HeldKey) return IsHeld(ref a);
            int many = a.ReadArrayHeader();
            if (key == WeaponsKey)
            {
                if (many > MostWeapons) return false;
                for (int i = 0; i < many; i++) if ((ulong)a.ReadInt() - 1 >= uint.MaxValue) return false;
                return true;
            }
            if (many != 9) return false;
            bool thing = a.ReadInt() != 0;
            long to = a.ReadInt();
            if (a.ReadAsText().Length > 64 || !(Away(a.ReadNumber(), a.ReadNumber(), a.ReadNumber()) <= WornReach) || !double.IsFinite(a.ReadNumber() + a.ReadNumber() + a.ReadNumber())) return false;
            if (SeenOf(m) is not { } me) return false;
            if (thing) return to is > 0 and <= uint.MaxValue && _s.Entities?.Find((uint)to) is { } e && e.Bucket == me.Bucket && Away(e.X - me.X, e.Y - me.Y, e.Z - me.Z) <= TieApart;
            return to != m.Number && Numbered(to) is { } other && SeenOf(other) is { } by && by.Bucket == me.Bucket && Away(by.X - me.X, by.Y - me.Y, by.Z - me.Z) <= TieApart;
        }
        catch (FormatException) { return false; }
    }
}
