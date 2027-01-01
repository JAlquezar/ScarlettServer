// SPDX-License-Identifier: Apache-2.0
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The traffic and the people that the games make by themselves, when a resource has something for them to do. While they have it nobody takes
/// them away to make room, and afterwards they are again like any other: whoever moves them sends them on their way.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the marks of a list: it is somebody of the street. The game that moves them keeps them meanwhile, and lets them go afterwards.</summary>
    public const int TaskStreet = 4;
    private const int MostStreetHeld = 24, MostStreetHeldInAll = 64, MostStreetCars = 16;
    private const double StreetCarsUsual = 45, StreetCarsMost = 200, BackInMetres = 60;
    private const int BackInMs = 30_000;
    /// <summary>Without anybody near who moves them, and without anything new to do.</summary>
    private const ulong StreetAloneMs = 30_000, StreetHeldMs = 600_000;

    private sealed class Held
    {
        public required string Resource { get; init; }
        /// <summary>The one that they drove when it began, also after they got out.</summary>
        public required uint Car { get; init; }
        public ulong SinceMs { get; set; }
        public ulong SeenMs { get; set; }
    }

    private readonly Dictionary<uint, Held> _held = [];
    private readonly HashSet<string> _streetWatchers = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _streetWatched;
    /// <summary>A resource has something to do with what the games make by themselves, also when there is only one player. From any thread.</summary>
    public bool StreetWatched => _streetWatched;

    private void DefineStreetPeople()
    {
        // (on). What is in the street of a player who has nobody near is not registered: nobody else would see it. A resource that has something
        // to do with it asks for it, and until it stops it is registered too.
        Define("ScarlettWatchStreet", (ResourceVm vm, ref MpReader a) => { WatchStreet(vm.Name, a.End || a.ReadTruth()); return Nothing; });
        // (x, y, z, metres, dimension). The cars that somebody of the street drives, the nearest first: { { car, driver, at, distance, busy }, ... }.
        Define("ScarlettGetStreetCars", (ResourceVm vm, ref MpReader a) =>
        {
            WatchStreet(vm.Name, true);
            (double x, double y, double z) = PlaceAt(ref a);
            double metres = a.End || a.NextIsNil ? StreetCarsUsual : a.ReadNumber();
            if (!a.End && a.NextIsNil) a.ReadRaw();
            int bucket = a.End || a.NextIsNil ? 0 : (int)Math.Clamp(a.ReadInt(), 0, int.MaxValue);
            metres = metres > 0 ? Math.Min(metres, StreetCarsMost) : 0;
            var found = (_s.Entities?.All() ?? []).Where(e => e.Bucket == bucket).Select(e => (Car: e, Driver: StreetDriverOf(e), Metres: Away(e.X - x, e.Y - y, e.Z - z)))
                .Where(f => f.Driver != 0 && f.Metres <= metres).OrderBy(f => f.Metres).Take(MostStreetCars).ToList();
            MpWriter w = new MpWriter().Array(1).Array(found.Count);
            foreach ((EntityView car, uint driver, double away) in found)
                w.Map(5).Text("car").Int(car.NetId).Text("driver").Int(driver).Text("at").Vector(car.X, car.Y, car.Z).Text("distance").Number(away).Text("busy").Bool(_chains.ContainsKey(driver));
            return w.ToArray();
        });
        // (car). It goes to the side of the street, stops and waits. True and its driver, or false and why.
        Define("ScarlettStopStreetCar", (ResourceVm vm, ref MpReader a) =>
        {
            if (CarAt(ref a) is not { } car) return NotDone("there is no such car");
            if (!_s.TasksOn()) return NotDone("the characters are off");
            if (_s.Entities?.Find(StreetDriverOf(car)) is not { } driver) return NotDone("nobody of the street drives it");
            if (WhyNotHold(vm.Name, driver) is { } no) return NotDone(no);
            if (_chains.GetValueOrDefault(driver.NetId) is not { Steps: [{ Kind: PedTask.Pull }, { Kind: PedTask.Stay }] })
                GiveTasks(vm.Name, driver, [new PedTaskStep(PedTask.Pull, Car: car.NetId), new PedTaskStep(PedTask.Stay)], 0);
            return new MpWriter().Array(2).Bool(true).Int(driver.NetId).ToArray();
        });
        // (car, or its driver). Whoever got out gets in again, and it is traffic once more. True, or false and why.
        Define("ScarlettFreeStreetCar", (ResourceVm vm, ref MpReader a) =>
        {
            long id = a.ReadInt();
            (uint who, Held? h) = _held.FirstOrDefault(p => p.Key == id || p.Value.Car == id);
            if (h is null) return NotDone("nobody has it");
            if (!h.Resource.Equals(vm.Name, StringComparison.OrdinalIgnoreCase)) return NotDone("another resource has it");
            if (GoesBack(who, h)) GiveTasks(vm.Name, _s.Entities!.Find(who)!, [new PedTaskStep(PedTask.Enter, Car: h.Car, Speed: 1, Number: -1, Ms: BackInMs)], 0);
            else StopTasks(who);
            return MpWriter.One(true);
        });
    }

    private void WatchStreet(string resource, bool on)
    {
        if (!(on ? _streetWatchers.Add(resource) : _streetWatchers.Remove(resource))) return;
        _streetWatched = _streetWatchers.Count > 0;
        _s.Entities?.ShareAlone(_streetWatched);
    }

    /// <summary>Zero: nobody, a player, somebody that a resource made, or the police that goes after a player.</summary>
    private uint StreetDriverOf(EntityView car)
    {
        if (car is not { Kind: Snet2EntityKind.Vehicle, Origin: Snet2EntityOrigin.Ambient, Dead: false, Pursuit: false }) return 0;
        uint id = car.PedSeats.FirstOrDefault(s => s.Seat == 0)?.EntityNetId ?? 0;
        return id != 0 && _s.Entities?.Find(id) is { Origin: Snet2EntityOrigin.Ambient, Dead: false } ? id : 0;
    }

    private bool GoesBack(uint who, Held h) =>
        _s.TasksOn() && h.Car != 0 && _s.Entities?.Find(who) is { Dead: false } e && e.ParentNetId == 0
        && _s.Entities.Find(h.Car) is { Dead: false } car && !car.Players.ContainsKey(0) && car.PedSeats.All(s => s.Seat != 0) && Away(e.X - car.X, e.Y - car.Y, e.Z - car.Z) <= BackInMetres;

    /// <summary>Why a resource cannot tell that one anything. What the resources make has no limit here.</summary>
    private string? WhyNotHold(string resource, EntityView e)
    {
        if (e.Origin != Snet2EntityOrigin.Ambient) return null;
        if (e.Pursuit) return "the police that goes after a player only obeys the game";
        if (_held.TryGetValue(e.NetId, out Held? h)) return h.Resource.Equals(resource, StringComparison.OrdinalIgnoreCase) ? null : "another resource has it";
        return _held.Count >= MostStreetHeldInAll || _held.Values.Count(o => o.Resource.Equals(resource, StringComparison.OrdinalIgnoreCase)) >= MostStreetHeld
            ? $"{MostStreetHeld} people of the street for each resource, and {MostStreetHeldInAll} for all" : null;
    }

    /// <summary>Gives the mark of the list.</summary>
    private int Hold(string resource, EntityView e)
    {
        if (e.Origin != Snet2EntityOrigin.Ambient) return 0;
        uint car = _held.TryGetValue(e.NetId, out Held? was) && was.Car != 0 ? was.Car : e.ParentNetId;
        _held[e.NetId] = new Held { Resource = resource, Car = car, SinceMs = Now, SeenMs = Now };
        _s.Entities?.SetOrphanMode(e.NetId, EntityOrphanMode.Stays);
        if (car != 0) _s.Entities?.SetOrphanMode(car, EntityOrphanMode.Stays);
        return TaskStreet;
    }

    private void LetGoOfStreet(uint netId)
    {
        if (!_held.Remove(netId, out Held? h)) return;
        _s.Entities?.SetOrphanMode(netId, EntityOrphanMode.Usual);
        if (h.Car != 0 && _held.Values.All(o => o.Car != h.Car)) _s.Entities?.SetOrphanMode(h.Car, EntityOrphanMode.Usual);
    }

    /// <summary>Nobody is there any more, or whoever stopped them forgot about them: nothing if they can go on with it.</summary>
    private string? StreetIsOver(uint netId, EntityView e, ulong now)
    {
        if (!_held.TryGetValue(netId, out Held? h)) return null;
        if (e.Owner.Length > 0) h.SeenMs = now;
        return now - h.SeenMs >= StreetAloneMs ? "alone" : now - h.SinceMs >= StreetHeldMs ? "time" : null;
    }
}
