using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>How much traffic and how many people there are in each dimension, and whether there is police. A race or an interior has its own.</summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of everybody: {traffic, people, police}. -1 is what the server says. The other dimensions have their number after it.</summary>
    public const string PopulationKey = "scarlett:population";
    /// <summary>{{dimension, x, y, z, metres, traffic, people}, ...}: the places with an amount of their own.</summary>
    public const string PopulationAreasKey = "scarlett:populationAreas";
    private const int MostPopulations = 512, MostPopulationAreas = 128, PopulationAreasPerResource = 64;
    private const double MostPopulation = 1.5;

    private sealed record PopulationArea(string Resource, int Bucket, double X, double Y, double Z, double Metres, double Traffic, double People);

    private readonly Dictionary<(string Resource, int Bucket), (double Traffic, double People, int Police)> _populations = [];
    private readonly SortedDictionary<int, PopulationArea> _populationAreas = [];
    private int _lastPopulationArea;

    private void DefinePopulation()
    {
        // (dimension, traffic, people, police). Nil is what the server says, and with the three this resource no longer says anything of it.
        Define("ScarlettSetPopulation", (ResourceVm vm, ref MpReader a) =>
        {
            long bucket = a.ReadInt();
            double traffic = PartOf(ref a), people = PartOf(ref a);
            int police = a.End || a.NextIsNil ? -1 : a.ReadTruth() ? 1 : 0;
            return MpWriter.One(bucket is >= 0 and <= int.MaxValue && !double.IsNaN(traffic + people) && Populate(vm, (int)bucket, traffic, people, police));
        });
        // Of FiveM: with or without what the game makes by itself.
        Define("SetRoutingBucketPopulationEnabled", (ResourceVm vm, ref MpReader a) =>
        {
            long bucket = a.ReadInt();
            double all = a.End || a.ReadTruth() ? -1 : 0;
            if (bucket is >= 0 and <= int.MaxValue) Populate(vm, (int)bucket, all, all, -1);
            return Nothing;
        });
        DefinePopulationAreas();
    }

    private void DefinePopulationAreas()
    {
        // (x, y, z, metres, traffic, people, dimension). Nil is what there is around it. The number of the place, or nothing when it cannot be.
        Define("ScarlettAddPopulationArea", (ResourceVm vm, ref MpReader a) =>
        {
            double x, y, z;
            if (IsVector(a)) (x, y, z) = a.ReadVector();
            else { x = a.ReadNumber(); y = a.ReadNumber(); z = a.ReadNumber(); }
            double metres = a.End ? 0 : a.ReadNumber(), traffic = PartOf(ref a), people = PartOf(ref a);
            long bucket = a.End || a.NextIsNil ? 0 : a.ReadInt();
            if (!double.IsFinite(x + y + z + metres + traffic + people) || metres is <= 0 or > 5000 || bucket is < 0 or > int.MaxValue) return [0x91, 0xC0];
            if (_populationAreas.Count >= MostPopulationAreas || _populationAreas.Values.Count(p => p.Resource == vm.Name) >= PopulationAreasPerResource)
            {
                _s.Log("WARN", $"script:{vm.Name}", $"ScarlettAddPopulationArea: {PopulationAreasPerResource} places for each resource, and {MostPopulationAreas} in all");
                return [0x91, 0xC0];
            }
            _populationAreas[++_lastPopulationArea] = new PopulationArea(vm.Name, (int)bucket, x, y, z, metres, traffic, people);
            TellPopulationAreas();
            return MpWriter.One((long)_lastPopulationArea);
        });
        Define("ScarlettRemovePopulationArea", (ResourceVm vm, ref MpReader a) =>
        {
            int id = a.End || a.NextIsNil ? 0 : (int)Math.Clamp(a.ReadInt(), 0, int.MaxValue);
            if (_populationAreas.GetValueOrDefault(id)?.Resource != vm.Name) return MpWriter.One(false);
            _populationAreas.Remove(id);
            TellPopulationAreas();
            return MpWriter.One(true);
        });
    }

    private void TellPopulationAreas()
    {
        MpWriter w = new MpWriter().Array(_populationAreas.Count);
        foreach (PopulationArea p in _populationAreas.Values) w.Array(7).Int(p.Bucket).Number(p.X).Number(p.Y).Number(p.Z).Number(p.Metres).Number(p.Traffic).Number(p.People);
        BagSet(GlobalBag, PopulationAreasKey, _populationAreas.Count == 0 ? [0xC0] : w.ToArray(), replicated: true);
        _s.Entities?.SetEmptyAreas(_populationAreas.Values.Select(p => new StreetArea(p.Bucket, p.X, p.Y, p.Z, p.Metres, p.Traffic == 0, p.People == 0)).ToArray());
    }

    /// <summary>NaN for what is not a number.</summary>
    private static double PartOf(ref MpReader a)
    {
        if (a.End) return -1;
        if (a.NextIsNil) { a.ReadRaw(); return -1; }
        double v = a.ReadNumber();
        return double.IsFinite(v) ? Math.Clamp(v, 0, MostPopulation) : double.NaN;
    }

    private bool Populate(ResourceVm vm, int bucket, double traffic, double people, int police)
    {
        var key = (vm.Name, bucket);
        if (traffic < 0 && people < 0 && police < 0) _populations.Remove(key);
        else if (!_populations.ContainsKey(key) && _populations.Count >= MostPopulations)
        {
            _s.Log("WARN", $"script:{vm.Name}", $"ScarlettSetPopulation: {MostPopulations} dimensions at most");
            return false;
        }
        else _populations[key] = (traffic, people, police);
        TellPopulation(bucket);
        return true;
    }

    /// <summary>Between two resources, the one that wants less.</summary>
    private void TellPopulation(int bucket)
    {
        var said = _populations.Where(p => p.Key.Bucket == bucket).Select(p => p.Value).ToArray();
        static double Least(IEnumerable<double> all) => all.Where(v => v >= 0).DefaultIfEmpty(-1).Min();
        double traffic = Least(said.Select(p => p.Traffic)), people = Least(said.Select(p => p.People));
        BagSet(GlobalBag, bucket == 0 ? PopulationKey : PopulationKey + ":" + bucket.ToString(CultureInfo.InvariantCulture),
            said.Length == 0 ? [0xC0] : new MpWriter().Array(3).Number(traffic).Number(people).Int((long)Least(said.Select(p => (double)p.Police))).ToArray(), replicated: true);
        _s.Entities?.SetEmpty(bucket, traffic == 0, people == 0);
    }

    private void PopulationWithout(string resource)
    {
        var gone = _populations.Keys.Where(k => k.Resource == resource).ToArray();
        foreach (var key in gone) _populations.Remove(key);
        foreach (int bucket in gone.Select(k => k.Bucket)) TellPopulation(bucket);
        int[] areas = _populationAreas.Where(p => p.Value.Resource == resource).Select(p => p.Key).ToArray();
        foreach (int id in areas) _populationAreas.Remove(id);
        if (areas.Length > 0) TellPopulationAreas();
    }
}
