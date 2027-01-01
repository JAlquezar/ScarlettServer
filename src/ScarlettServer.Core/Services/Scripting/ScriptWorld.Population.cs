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
    private const int MostPopulations = 512;
    private const double MostPopulation = 1.5;

    private readonly Dictionary<(string Resource, int Bucket), (double Traffic, double People, int Police)> _populations = [];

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
    }
}
