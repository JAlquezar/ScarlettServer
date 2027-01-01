using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Places where a resource wants a parked vehicle. There may be thousands: each one only exists while somebody is near, and the
/// one that a player takes stops being of the resource.
/// </summary>
public sealed partial class ScriptWorld
{
    private const int SpotsPerResource = 1024, MostSpots = 4096, SpotsEachTurn = 8, ParkingMs = 1000, UsualRefillSeconds = 600;
    /// <summary>Metres. Nobody sees it appear nor go, and a place is not filled again in front of somebody.</summary>
    private const double SpotComes = 300, SpotGoes = 400, SpotUnseen = 80, SpotMoved = 6, SpotRoom = 4;

    private sealed class Spot
    {
        public required int Id { get; init; }
        public required string Resource { get; init; }
        public required ulong Model { get; init; }
        public required double X { get; init; }
        public required double Y { get; init; }
        public required double Z { get; init; }
        public required double Heading { get; init; }
        public string Plate { get; set; } = "";
        public double? Fuel { get; set; }
        public bool Locked { get; set; }
        /// <summary>Zero: once it is taken there is no other.</summary>
        public long RefillMs { get; set; } = UsualRefillSeconds * 1000L;
        public uint Car { get; set; }
        public ulong? TakenMs { get; set; }
    }

    private readonly Dictionary<int, Spot> _spots = [];
    private int _lastSpot;
    private ulong _nextParkingMs;

    private void DefineParking()
    {
        // ScarlettParkVehicle(model, x, y, z, heading, { plate, fuel, locked, refill })
        Define("ScarlettParkVehicle", (ResourceVm vm, ref MpReader a) =>
        {
            ulong model = ModelAt(ref a);
            double x, y, z;
            if (IsVector(a)) (x, y, z) = a.ReadVector();
            else { x = a.ReadNumber(); y = a.ReadNumber(); z = a.ReadNumber(); }
            double heading = a.End || a.NextIsNil ? 0 : a.ReadNumber();
            if (!double.IsFinite(x + y + z + heading)) return MpWriter.One(0L);
            if (_spots.Count >= MostSpots || _spots.Values.Count(s => s.Resource == vm.Name) >= SpotsPerResource)
            {
                _s.Log("WARN", $"script:{vm.Name}", $"ScarlettParkVehicle: {SpotsPerResource} places for each resource, and {MostSpots} in all");
                return MpWriter.One(0L);
            }
            var spot = new Spot { Id = ++_lastSpot, Resource = vm.Name, Model = model, X = x, Y = y, Z = z, Heading = heading };
            if (!a.End && !a.NextIsNil && a.TryReadMapHeader(out int options))
                for (int i = 0; i < options; i++)
                {
                    string key = a.ReadAsText();
                    if (key == "plate") spot.Plate = a.ReadAsText();
                    else if (key == "fuel") spot.Fuel = Math.Clamp(a.ReadNumber(), 0, 100);
                    else if (key == "locked") spot.Locked = a.ReadTruth();
                    else if (key == "refill") spot.RefillMs = (long)(Math.Clamp(a.ReadNumber(), 0, 86_400) * 1000);
                    else a.ReadRaw();
                }
            _spots[spot.Id] = spot;
            _nextParkingMs = 0;
            return MpWriter.One((long)spot.Id);
        });
        Define("ScarlettUnparkVehicle", (ResourceVm vm, ref MpReader a) =>
        {
            if (!_spots.TryGetValue((int)a.ReadInt(), out Spot? spot) || spot.Resource != vm.Name) return MpWriter.One(false);
            _spots.Remove(spot.Id);
            if (spot.Car != 0) _s.Entities?.Delete(spot.Car);
            return MpWriter.One(true);
        });
        Define("ScarlettGetParkedVehicle", (ResourceVm _, ref MpReader a) => MpWriter.One(_spots.TryGetValue((int)a.ReadInt(), out Spot? spot) ? (long)spot.Car : 0L));
    }

    private void SpotsWithout(string resource)
    {
        foreach (Spot s in _spots.Values.Where(s => s.Resource == resource).ToArray()) _spots.Remove(s.Id);
    }

    /// <summary>Once each second. Gives when it has to be called again.</summary>
    private ulong ParkingTurn()
    {
        if (_spots.Count == 0 || _s.Entities is not { } entities) return ulong.MaxValue;
        ulong now = Now;
        if (now < _nextParkingMs) return _nextParkingMs;
        _nextParkingMs = now + ParkingMs;
        (double X, double Y)[] people = _members.Values.Select(m => _s.FindPlayer(m.Id)).Where(p => p is { Bucket: 0 }).Select(p => (p!.X, p.Y)).ToArray();
        IReadOnlyList<EntityView>? all = null;
        int made = 0;
        foreach (Spot s in _spots.Values.ToArray())
        {
            double near = people.Length == 0 ? double.MaxValue : people.Min(p => Math.Sqrt((p.X - s.X) * (p.X - s.X) + (p.Y - s.Y) * (p.Y - s.Y)));
            if (s.Car != 0) { Watch(s, entities, near, now); continue; }
            if (near > SpotComes || made >= SpotsEachTurn || (s.TakenMs is { } taken && (s.RefillMs == 0 || near < SpotUnseen || now - taken < (ulong)s.RefillMs))) continue;
            all ??= entities.All();
            if (all.Any(e => e.Kind == Snet2EntityKind.Vehicle && e.Bucket == 0 && Apart(s, e) < SpotRoom)) continue;
            s.Car = entities.Create(s.Resource, Snet2EntityKind.Vehicle, s.Model, s.X, s.Y, s.Z, s.Heading, 0, parked: true);
            if (s.Car == 0) break;  // no room for more, or the registry is off
            made++;
            s.TakenMs = null;
            string bag = EntityBag + s.Car;
            if (s.Plate.Length > 0) SetPlate(bag, s.Plate);
            if (s.Fuel is { } fuel) entities.SetFuel(s.Car, fuel);
            if (s.Locked) Relock(bag, l => l.Closed = true);
        }
        return _nextParkingMs;
    }

    private void Watch(Spot s, IScriptEntities entities, double near, ulong now)
    {
        uint car = s.Car;
        EntityView? e = entities.Find(car);
        if (e is not null && e.Players.Count == 0 && e.Health > 0 && Apart(s, e) < SpotMoved)
        {
            if (near <= SpotGoes) return;
            entities.Delete(car);
            s.Car = 0;
            return;
        }
        s.Car = 0;
        s.TakenMs = now;
        if (e is null) return;
        entities.LetGo(car);
        int who = e.Players.TryGetValue(0, out string? driver) ? NumberOf(driver) : 0;
        Emit("scarlett:parkedVehicleTaken", new MpWriter().Array(3).Int(s.Id).Int(car).Int(who).ToArray());
    }

    private static double Apart(Spot s, EntityView e) => Math.Sqrt((s.X - e.X) * (s.X - e.X) + (s.Y - e.Y) * (s.Y - e.Y) + (s.Z - e.Z) * (s.Z - e.Z));
}
