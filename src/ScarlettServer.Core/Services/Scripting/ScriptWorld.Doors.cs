using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The doors of the buildings. A resource shuts with a key the ones around a place, for everybody or for a player, and the ones that a player
/// opens or breaks are open for the rest. Each game has its doors; here is who may open them and which ones are open.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of everybody and in the one of a player: {{x, y, z, metres, locked}, ...}. Only the server writes it.</summary>
    public const string DoorRulesKey = "scarlett:doorRules";
    /// <summary>{door, player, how open in hundredths, whether it was forced, ...}. The other dimensions have their number after it.</summary>
    public const string OpenDoorsKey = "scarlett:openDoors";
    /// <summary>In the state of a player, the dimension that they are in. Nothing in the first one.</summary>
    public const string BucketKey = "scarlett:bucket";
    /// <summary>What a client sends when its player moves a door (ScriptWorldDoors.h).</summary>
    public const string DoorMovedEvent = "scarlett:doorMoved";
    private const int MostDoorRules = 128, MostOpenDoors = 96, DoorsPerPlayer = 20, DoorWindowMs = 2000, DoorKeptMs = 8000, DoorTurnMs = 500;
    private const double MostDoorMetres = 200, DoorReach = 10, DoorSeen = 150;

    private sealed class OpenDoor { public int By, Ratio; public bool Forced; public long LastMs; public double X, Y, Z; }

    private readonly Dictionary<(string Resource, int Number, long X, long Y, long Z), (double X, double Y, double Z, double Metres, bool Locked)> _doorRules = [];
    private readonly SortedDictionary<(int Bucket, long Id), OpenDoor> _openDoors = [];
    private readonly HashSet<int> _doorsChanged = [];
    private readonly Dictionary<int, (long SinceMs, int Count)> _doorNews = [];
    private readonly Dictionary<int, int> _buckets = [];
    private ulong _nextDoorsMs;

    private void DefineDoors() =>
        // (player, x, y, z, metres, locked). -1 is everybody. Without the last one this resource no longer says anything of that place.
        Define("ScarlettLockDoors", (ResourceVm vm, ref MpReader a) =>
        {
            if (NumberOrAll(ref a) is not { } number) return MpWriter.One(false);
            double x, y, z;
            if (IsVector(a)) (x, y, z) = a.ReadVector();
            else { x = a.ReadNumber(); y = a.ReadNumber(); z = a.ReadNumber(); }
            double metres = a.ReadNumber();
            if (!double.IsFinite(x + y + z) || Math.Abs(x) > 1e6 || Math.Abs(y) > 1e6 || Math.Abs(z) > 1e6 || !(metres > 0 && metres <= MostDoorMetres)) return MpWriter.One(false);
            var key = (vm.Name, number, (long)Math.Round(x * 10), (long)Math.Round(y * 10), (long)Math.Round(z * 10));
            if (a.End || a.NextIsNil) _doorRules.Remove(key);
            else if (!_doorRules.ContainsKey(key) && _doorRules.Keys.Count(k => k.Number == number) >= MostDoorRules)
            {
                _s.Log("WARN", $"script:{vm.Name}", $"ScarlettLockDoors: {MostDoorRules} places for a player, and for everybody");
                return MpWriter.One(false);
            }
            else _doorRules[key] = (x, y, z, metres, a.ReadTruth());
            TellDoorRules(number);
            return MpWriter.One(true);
        });

    /// <summary>The last one counts: what is said of the player, and between two of the same, the one that locks.</summary>
    private IEnumerable<(double X, double Y, double Z, double Metres, bool Locked)> DoorRulesOf(int number) => _doorRules.Where(r => r.Key.Number == number).Select(r => r.Value).OrderBy(r => r.Locked);

    private void TellDoorRules(int number)
    {
        var said = DoorRulesOf(number).ToArray();
        MpWriter w = new MpWriter().Array(said.Length);
        foreach (var r in said) w.Array(5).Number(r.X).Number(r.Y).Number(r.Z).Number(r.Metres).Bool(r.Locked);
        BagSet(BagOf(number), DoorRulesKey, said.Length == 0 ? [0xC0] : w.ToArray(), replicated: true);
    }

    private static double Away(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

    private bool LockedFor(int number, double x, double y, double z) =>
        DoorRulesOf(0).Concat(DoorRulesOf(number)).LastOrDefault(r => Away(r.X - x, r.Y - y, r.Z - z) <= r.Metres).Locked;

    /// <summary>The game of that player says that they opened a door, broke it or shut it. Only of one that is next to them and that they have the key of.</summary>
    private void DoorMoved(Member m, byte[] data)
    {
        long id, now = (long)Now;
        double x, y, z, ratio;
        bool forced;
        try
        {
            var r = new MpReader(data);
            if (r.ReadArrayHeader() != 6) return;
            id = r.ReadInt(); x = r.ReadNumber(); y = r.ReadNumber(); z = r.ReadNumber(); ratio = r.ReadNumber(); forced = r.ReadTruth();
        }
        catch (FormatException) { return; }
        (long since, int count) = _doorNews.GetValueOrDefault(m.Number);
        _doorNews[m.Number] = now - since > DoorWindowMs ? (now, 1) : (since, count + 1);
        if (now - since <= DoorWindowMs && count >= DoorsPerPlayer) return;
        if (SeenOf(m) is not { } p || id == 0 || !(Math.Abs(ratio) <= 1) || !(Away(p.X - x, p.Y - y, p.Z - z) <= DoorReach) || LockedFor(m.Number, x, y, z)) return;
        var key = (p.Bucket, id);
        int hundredths = (int)Math.Round(ratio * 100);
        bool known = _openDoors.TryGetValue(key, out OpenDoor? door);
        // The same number somewhere else is not the same door.
        if (known && Away(door!.X - x, door.Y - y, door.Z - z) > DoorReach) return;
        if (Math.Abs(hundredths) <= 5)
        {
            if (known && (door!.By == m.Number || door.By == 0)) { _openDoors.Remove(key); DoorsChanged(p.Bucket); }
            return;
        }
        if (!known && _openDoors.Keys.Count(k => k.Bucket == p.Bucket) >= MostOpenDoors) return;
        if (known && door!.By != 0 && door.By != m.Number) return;
        bool news = !known || door!.By != m.Number || Math.Abs(door.Ratio - hundredths) > 10 || (forced && !door.Forced);
        if (!known) _openDoors[key] = door = new OpenDoor { X = x, Y = y, Z = z };
        bool broke = forced && !door!.Forced;
        (door!.By, door.Ratio, door.LastMs) = (m.Number, hundredths, now);
        door.Forced |= forced;
        if (news) DoorsChanged(p.Bucket);
        if (broke) Emit("scarlett:doorForced", new MpWriter().Array(4).Int(m.Number).Number(x).Number(y).Number(z).ToArray());
    }

    private void DoorsChanged(int bucket) { if (_doorsChanged.Add(bucket) && _doorsChanged.Count == 1) Post(TellOpenDoors); }

    private void TellOpenDoors()
    {
        foreach (int bucket in _doorsChanged)
        {
            var open = _openDoors.Where(d => d.Key.Bucket == bucket).ToArray();
            MpWriter w = new MpWriter().Array(open.Length * 4);
            foreach (((_, long id), OpenDoor d) in open) w.Int(id).Int(d.By).Int(d.Ratio).Bool(d.Forced);
            BagSet(GlobalBag, bucket == 0 ? OpenDoorsKey : OpenDoorsKey + ":" + bucket.ToString(CultureInfo.InvariantCulture), open.Length == 0 ? [0xC0] : w.ToArray(), replicated: true);
        }
        _doorsChanged.Clear();
    }

    /// <summary>Twice each second while there is somebody. A door is open while the game of who opened it says so, and a broken one while there is somebody around.</summary>
    private ulong DoorsTurn()
    {
        ulong now = Now;
        if (_members.IsEmpty && _openDoors.Count == 0) return ulong.MaxValue;
        if (now < _nextDoorsMs) return _nextDoorsMs;
        _nextDoorsMs = now + DoorTurnMs;
        (int Number, RelayPlayer At)[] people = [.. _members.Values.Select(m => (m.Number, At: SeenOf(m))).Where(p => p.At is not null).Select(p => (p.Number, p.At!))];
        foreach ((int number, RelayPlayer at) in people)
        {
            if (_buckets.GetValueOrDefault(number) == at.Bucket) continue;
            _buckets[number] = at.Bucket;
            BagSet(BagOf(number), BucketKey, at.Bucket == 0 ? [0xC0] : new MpWriter().Int(at.Bucket).ToArray(), replicated: true);
        }
        foreach (((int bucket, long id), OpenDoor d) in _openDoors.ToArray())
        {
            double nearest = people.Where(p => p.At.Bucket == bucket).Select(p => Away(p.At.X - d.X, p.At.Y - d.Y, p.At.Z - d.Z)).DefaultIfEmpty(double.MaxValue).Min();
            if (d.Forced ? nearest > DoorSeen : (long)now - d.LastMs > DoorKeptMs) _openDoors.Remove((bucket, id));
            // Whoever broke it went away, and when they come back it has to be open for them too.
            else if (d.Forced && d.By != 0 && !people.Any(p => p.Number == d.By && p.At.Bucket == bucket && Away(p.At.X - d.X, p.At.Y - d.Y, p.At.Z - d.Z) <= DoorReach)) d.By = 0;
            else continue;
            DoorsChanged(bucket);
        }
        return _nextDoorsMs;
    }

    private void DoorsWithoutResource(string resource)
    {
        var gone = _doorRules.Keys.Where(k => k.Resource == resource).ToArray();
        foreach (var key in gone) _doorRules.Remove(key);
        foreach (int number in gone.Select(k => k.Number).Distinct()) TellDoorRules(number);
    }

    private void ForgetDoorsOf(int number)
    {
        foreach (var key in _doorRules.Keys.Where(k => k.Number == number).ToArray()) _doorRules.Remove(key);
        _doorNews.Remove(number);
        _buckets.Remove(number);
    }
}
