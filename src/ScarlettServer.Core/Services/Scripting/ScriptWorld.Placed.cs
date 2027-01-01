using System.Globalization;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Things that a resource puts in the world and that do not move by themselves: objects, people who stay where they are, objects that somebody or a
/// vehicle carries, and fires. They are shared data and not entities of the network: each game makes the ones that its player has near, so whoever
/// arrives later has them too, and a thousand of them cost nothing to who is far away.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of everybody, one for each square with something: scarlett:placed:dimension:x:y.</summary>
    public const string PlacedKey = "scarlett:placed";
    /// <summary>In the state of a player or of an entity: {{id, model, bone, x, y, z, pitch, roll, yaw}, ...}. Only the server writes it.</summary>
    public const string WornKey = "scarlett:worn";
    /// <summary>{{id, x, y, z, reach, gas}, ...}. The other dimensions have their number after it.</summary>
    public const string FiresKey = "scarlett:fires";
    /// <summary>In the state of a player, written by their game: what its resources hang from their body. {{model, bone, x, y, z, pitch, roll, yaw}, ...}.</summary>
    public const string HeldKey = "scarlett:held";
    public const int PlacedSquare = 128;
    private const int PlacedPerResource = 1024, MostPlaced = 4096, WornByOne = 8, MostWorn = 1024, MostFires = 64;
    private const int MostHeld = 6;
    private const double UsualSight = 120, PersonSight = 80, LeastSight = 10, MostSight = 250, WornReach = 5;

    private sealed class Placed
    {
        public required int Id { get; init; }
        public required string Resource { get; init; }
        public required ulong Model { get; init; }
        public bool Person { get; init; }
        public int Bucket { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        public double Pitch { get; set; }
        public double Roll { get; set; }
        public double Heading { get; set; }
        public bool Solid { get; set; } = true;
        public double Sight { get; set; }
        /// <summary>What a person does: a scenario, or a clip after its dictionary.</summary>
        public string Does { get; set; } = "";
        public string Clip { get; set; } = "";
        public (int Bucket, int X, int Y) Square => (Bucket, (int)Math.Floor(X / PlacedSquare), (int)Math.Floor(Y / PlacedSquare));
    }

    private sealed record Worn(int Id, string Resource, string Bag, ulong Model, string Bone, double X, double Y, double Z, double Pitch, double Roll, double Yaw);
    private sealed record PlacedFire(int Id, string Resource, int Bucket, double X, double Y, double Z, int Reach, bool Gas, ulong UntilMs);

    private readonly SortedDictionary<int, Placed> _placed = [];
    private readonly SortedDictionary<int, Worn> _worn = [];
    private readonly SortedDictionary<int, PlacedFire> _placedFires = [];
    private readonly HashSet<(int, int, int)> _squaresChanged = [];
    private int _lastPlaced;

    private void DefinePlaced()
    {
        // (model, x, y, z, heading, { bucket, pitch, roll, solid, sight })
        Define("ScarlettPlaceObject", (ResourceVm vm, ref MpReader a) => MpWriter.One((long)Place(vm, ref a, person: false)));
        // (model, x, y, z, heading, { bucket, sight, scenario = 'name', clip = { 'dictionary', 'clip' } })
        Define("ScarlettPlacePed", (ResourceVm vm, ref MpReader a) => MpWriter.One((long)Place(vm, ref a, person: true)));
        Define("ScarlettMovePlaced", (ResourceVm vm, ref MpReader a) =>
        {
            if (_placed.GetValueOrDefault((int)a.ReadInt()) is not { } p || p.Resource != vm.Name) return MpWriter.One(false);
            (double x, double y, double z) = PlaceAt(ref a);
            if (!InTheMap(x, y, z)) return MpWriter.One(false);
            SquareChanged(p);
            (p.X, p.Y, p.Z) = (x, y, z);
            if (!a.End && !a.NextIsNil && a.ReadNumber() is var heading && double.IsFinite(heading)) p.Heading = heading % 360;
            SquareChanged(p);
            return MpWriter.One(true);
        });
        // (number, { scenario = 'name' } or { clip = { 'dictionary', 'clip' } }): the same person does something else. Without the second one, nothing.
        Define("ScarlettActPlaced", (ResourceVm vm, ref MpReader a) =>
        {
            if (_placed.GetValueOrDefault((int)a.ReadInt()) is not { Person: true } p || p.Resource != vm.Name) return MpWriter.One(false);
            (p.Does, p.Clip) = ("", "");
            if (!a.End && a.TryReadMapHeader(out int options)) for (int i = 0; i < options; i++) ReadAct(p, a.ReadAsText(), ref a);
            SquareChanged(p);
            return MpWriter.One(true);
        });
        // Whatever it is: something placed, something carried or a fire.
        Define("ScarlettRemovePlaced", (ResourceVm vm, ref MpReader a) => MpWriter.One(RemovePlaced((int)a.ReadInt(), vm.Name)));
        // Where it is and in which dimension, or nothing.
        Define("ScarlettGetPlaced", (ResourceVm _, ref MpReader a) => _placed.GetValueOrDefault((int)a.ReadInt()) is { } p
            ? new MpWriter().Array(2).Vector(p.X, p.Y, p.Z).Int(p.Bucket).ToArray() : MpWriter.OneRaw(MpWriter.Nil));
        // (body or vehicle, model, bone, x, y, z, pitch, roll, yaw)
        Define("ScarlettAttachObject", (ResourceVm vm, ref MpReader a) =>
        {
            long to = a.ReadInt();
            string? bag = to >= PlayerPeds ? Numbered(to - PlayerPeds) is { } m ? PlayerBag + m.Number.ToString(CultureInfo.InvariantCulture) : null
                : to > 0 && _s.Entities?.Find((uint)to) is { } e ? BagOf(e) : null;
            ulong model = ModelAt(ref a);
            string bone = a.ReadAsText();
            double[] at = ReadPlace(ref a);
            foreach (double one in at) if (!double.IsFinite(one)) return MpWriter.One(0L);
            if (bag is null || bone.Length > 64 || Away(at[0], at[1], at[2]) > WornReach) return MpWriter.One(0L);
            if (_worn.Count >= MostWorn || _worn.Values.Count(w => w.Bag == bag) >= WornByOne)
            {
                _s.Log("WARN", $"script:{vm.Name}", $"ScarlettAttachObject: {WornByOne} things on each body or vehicle, and {MostWorn} in all");
                return MpWriter.One(0L);
            }
            _worn[++_lastPlaced] = new Worn(_lastPlaced, vm.Name, bag, model, bone, at[0], at[1], at[2], at[3], at[4], at[5]);
            TellWorn(bag);
            return MpWriter.One((long)_lastPlaced);
        });
        // (x, y, z, reach, { gas, seconds, bucket })
        Define("ScarlettStartFire", (ResourceVm vm, ref MpReader a) =>
        {
            (double x, double y, double z) = PlaceAt(ref a);
            int reach = a.End || a.NextIsNil ? (int)NilIsZero(ref a) : (int)Math.Clamp(a.ReadNumber(), 0, 25), bucket = 0;
            bool gas = false;
            ulong until = ulong.MaxValue;
            if (!a.End && a.TryReadMapHeader(out int options))
                for (int i = 0; i < options; i++)
                {
                    string key = a.ReadAsText();
                    if (key == "gas") gas = a.ReadTruth();
                    else if (key == "seconds") until = Now + (ulong)(Math.Clamp(a.ReadNumber(), 1, 86_400) * 1000);
                    else if (key == "bucket") bucket = BucketIn(ref a);
                    else a.ReadRaw();
                }
            if (!InTheMap(x, y, z)) return MpWriter.One(0L);
            if (_placedFires.Count >= MostFires)
            {
                _s.Log("WARN", $"script:{vm.Name}", $"ScarlettStartFire: {MostFires} fires in all");
                return MpWriter.One(0L);
            }
            _placedFires[++_lastPlaced] = new PlacedFire(_lastPlaced, vm.Name, bucket, x, y, z, reach, gas, until);
            TellFires(bucket);
            return MpWriter.One((long)_lastPlaced);
        });
    }

    /// <summary>A few things near the body, or nothing. The games of the others make them, so nothing else is passed on.</summary>
    private static bool IsHeld(ref MpReader a)
    {
        int many = a.ReadArrayHeader();
        if (many > MostHeld) return false;
        for (int i = 0; i < many; i++)
        {
            if (a.ReadArrayHeader() != 8 || (ulong)a.ReadInt() <= uint.MaxValue || a.ReadAsText().Length > 64) return false;
            if (!(Away(a.ReadNumber(), a.ReadNumber(), a.ReadNumber()) <= WornReach) || !double.IsFinite(a.ReadNumber() + a.ReadNumber() + a.ReadNumber())) return false;
        }
        return true;
    }

    private static double NilIsZero(ref MpReader a) { if (!a.End) a.ReadRaw(); return 0; }
    private static bool InTheMap(double x, double y, double z) => double.IsFinite(x + y + z) && Math.Abs(x) < 1e5 && Math.Abs(y) < 1e5 && Math.Abs(z) < 1e5;
    private static int BucketIn(ref MpReader a) => (int)Math.Clamp(a.ReadInt(), 0, int.MaxValue);
    private static (double X, double Y, double Z) PlaceAt(ref MpReader a) => IsVector(a) ? a.ReadVector() : (a.ReadNumber(), a.ReadNumber(), a.ReadNumber());

    private int Place(ResourceVm vm, ref MpReader a, bool person)
    {
        ulong model = ModelAt(ref a);
        (double x, double y, double z) = PlaceAt(ref a);
        double heading = a.End || a.NextIsNil ? NilIsZero(ref a) : a.ReadNumber();
        if (!InTheMap(x, y, z) || !double.IsFinite(heading)) return 0;
        if (_placed.Count >= MostPlaced || _placed.Values.Count(p => p.Resource == vm.Name) >= PlacedPerResource)
        {
            _s.Log("WARN", $"script:{vm.Name}", $"{(person ? "ScarlettPlacePed" : "ScarlettPlaceObject")}: {PlacedPerResource} for each resource, and {MostPlaced} in all");
            return 0;
        }
        var one = new Placed { Id = ++_lastPlaced, Resource = vm.Name, Model = model, Person = person, X = x, Y = y, Z = z, Heading = heading % 360, Sight = person ? PersonSight : UsualSight };
        if (!a.End && a.TryReadMapHeader(out int options))
            for (int i = 0; i < options; i++)
            {
                string key = a.ReadAsText();
                if (key == "bucket") one.Bucket = BucketIn(ref a);
                else if (key == "pitch") one.Pitch = Angle(ref a);
                else if (key == "roll") one.Roll = Angle(ref a);
                else if (key == "solid") one.Solid = a.ReadTruth();
                else if (key == "sight") one.Sight = Math.Clamp(a.ReadNumber(), LeastSight, MostSight);
                else ReadAct(one, key, ref a);
            }
        _placed[one.Id] = one;
        SquareChanged(one);
        return one.Id;

        static double Angle(ref MpReader a) => a.ReadNumber() is var v && double.IsFinite(v) ? v % 360 : 0;
    }

    /// <summary>What a person does: a scenario, or a clip.</summary>
    private static void ReadAct(Placed p, string key, ref MpReader a)
    {
        if (key == "scenario") p.Does = Short(a.ReadAsText());
        else if (key == "clip" && a.NextIsArray && a.ReadArrayHeader() is var n)
            for (int k = 0; k < n; k++)
                if (k == 0) p.Does = Short(a.ReadAsText());
                else if (k == 1) p.Clip = Short(a.ReadAsText());
                else a.ReadRaw();
        else a.ReadRaw();

        static string Short(string text) => text.Length <= 128 ? text : "";
    }

    private bool RemovePlaced(int id, string resource)
    {
        if (_placed.GetValueOrDefault(id) is { } p && p.Resource == resource) { _placed.Remove(id); SquareChanged(p); return true; }
        if (_worn.GetValueOrDefault(id) is { } w && w.Resource == resource) { _worn.Remove(id); TellWorn(w.Bag); return true; }
        if (_placedFires.GetValueOrDefault(id) is { } f && f.Resource == resource) { _placedFires.Remove(id); TellFires(f.Bucket); return true; }
        return false;
    }

    /// <summary>A resource places many at once: each square is said once, when it has finished.</summary>
    private void SquareChanged(Placed p) { if (_squaresChanged.Add(p.Square) && _squaresChanged.Count == 1) Post(TellSquares); }

    private void TellSquares()
    {
        var all = _placed.Values.Where(p => _squaresChanged.Contains(p.Square)).ToLookup(p => p.Square);
        foreach ((int, int, int) square in _squaresChanged)
        {
            Placed[] here = [.. all[square]];
            MpWriter w = new MpWriter().Array(here.Length);
            foreach (Placed p in here)
                w.Array(13).Int(p.Id).Bool(p.Person).Int(unchecked((long)p.Model)).Number(p.X).Number(p.Y).Number(p.Z).Number(p.Pitch).Number(p.Roll).Number(p.Heading)
                    .Bool(p.Solid).Number(p.Sight).Text(p.Does).Text(p.Clip);
            BagSet(GlobalBag, string.Create(CultureInfo.InvariantCulture, $"{PlacedKey}:{square.Item1}:{square.Item2}:{square.Item3}"), here.Length == 0 ? [0xC0] : w.ToArray(), replicated: true);
        }
        _squaresChanged.Clear();
    }

    private void TellWorn(string bag)
    {
        Worn[] all = [.. _worn.Values.Where(x => x.Bag == bag)];
        MpWriter w = new MpWriter().Array(all.Length);
        foreach (Worn o in all)
            w.Array(9).Int(o.Id).Int(unchecked((long)o.Model)).Text(o.Bone).Number(o.X).Number(o.Y).Number(o.Z).Number(o.Pitch).Number(o.Roll).Number(o.Yaw);
        BagSet(bag, WornKey, all.Length == 0 ? [0xC0] : w.ToArray(), replicated: true);
    }

    private void TellFires(int bucket)
    {
        PlacedFire[] all = [.. _placedFires.Values.Where(f => f.Bucket == bucket)];
        MpWriter w = new MpWriter().Array(all.Length);
        foreach (PlacedFire f in all) w.Array(6).Int(f.Id).Number(f.X).Number(f.Y).Number(f.Z).Int(f.Reach).Bool(f.Gas);
        BagSet(GlobalBag, bucket == 0 ? FiresKey : FiresKey + ":" + bucket.ToString(CultureInfo.InvariantCulture), all.Length == 0 ? [0xC0] : w.ToArray(), replicated: true);
    }

    /// <summary>Puts out the fires whose time is over. Gives when the next one is.</summary>
    private ulong FiresTurn()
    {
        if (_placedFires.Count == 0) return ulong.MaxValue;
        ulong now = Now;
        foreach (PlacedFire f in _placedFires.Values.Where(f => f.UntilMs <= now).ToArray()) RemovePlaced(f.Id, f.Resource);
        return _placedFires.Count == 0 ? ulong.MaxValue : _placedFires.Values.Min(f => f.UntilMs);
    }

    private void PlacedWithout(string resource)
    {
        int[] gone = [.. _placed.Values.Where(p => p.Resource == resource).Select(p => p.Id), .. _worn.Values.Where(w => w.Resource == resource).Select(w => w.Id),
            .. _placedFires.Values.Where(f => f.Resource == resource).Select(f => f.Id)];
        foreach (int id in gone) RemovePlaced(id, resource);
    }

    /// <summary>The one that carried them is gone, and its state with it.</summary>
    private void ForgetWornBy(string bag) { foreach (int id in _worn.Values.Where(w => w.Bag == bag).Select(w => w.Id).ToArray()) _worn.Remove(id); }
}
