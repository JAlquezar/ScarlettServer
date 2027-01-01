using System.Security.Cryptography;

namespace ScarlettServer.Services.Scripting;

/// <summary>What a resource wants to change in the world of the server. What is null stays as it is.</summary>
public sealed record WorldWish(int? Hour = null, int? Minute = null, string? Weather = null, double? Traffic = null, double? Peds = null, bool? Cops = null);

/// <summary>What a resource spends. CpuMs is for each second, in the last few of them.</summary>
public sealed record ResourceUsage(string Name, double CpuMs, ulong MemoryBytes, ulong PeakMemoryBytes, uint Threads, uint Cuts, uint Errors);

/// <summary>Tools for whoever writes resources: the world, how often an event may arrive, a word that nobody guesses, and what each resource spends.</summary>
public sealed partial class ScriptWorld
{
    private const long UsageEveryMs = 1000, UsageWindowMs = 10_000;
    private const double MostEventsPerSecond = 500;
    private const string TokenLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    /// <summary>Which resource chose the limit of each event.</summary>
    private readonly Dictionary<string, uint> _limits = new(StringComparer.OrdinalIgnoreCase);
    private long _usageAt;

    private void DefineTools()
    {
        bool Wish(ResourceVm vm, string order, string name, WorldWish? wish) => MayOrder(vm, order, name) && wish is not null && _s.ChangeWorld(wish);
        Define("SetServerTime", (ResourceVm vm, ref MpReader a) =>
        {
            int hour = (int)Math.Clamp(a.ReadNumber(), 0, 23), minute = a.End || a.NextIsNil ? 0 : (int)Math.Clamp(a.ReadNumber(), 0, 59);
            return MpWriter.One(Wish(vm, "time", "SetServerTime", new WorldWish(Hour: hour, Minute: minute)));
        });
        Define("SetServerWeather", (ResourceVm vm, ref MpReader a) =>
            MpWriter.One(Wish(vm, "weather", "SetServerWeather", WorldSyncService.WeatherOf(a.ReadString()) is { } w ? new WorldWish(Weather: w) : null)));
        Define("SetServerTraffic", (ResourceVm vm, ref MpReader a) => MpWriter.One(Wish(vm, "traffic", "SetServerTraffic", new WorldWish(Traffic: a.ReadNumber()))));
        Define("SetServerPeds", (ResourceVm vm, ref MpReader a) => MpWriter.One(Wish(vm, "peds", "SetServerPeds", new WorldWish(Peds: a.ReadNumber()))));
        Define("SetServerCops", (ResourceVm vm, ref MpReader a) => MpWriter.One(Wish(vm, "cops", "SetServerCops", new WorldWish(Cops: a.ReadTruth()))));
        Define("GetServerWorld", (ResourceVm _, ref MpReader _) =>
        {
            WorldWish w = _s.World();
            return new MpWriter().Array(1).Map(6).Text("hour").Int(w.Hour ?? 12).Text("minute").Int(w.Minute ?? 0).Text("weather").Text(w.Weather ?? "clear")
                .Text("traffic").Number(w.Traffic ?? 1).Text("peds").Number(w.Peds ?? 1).Text("cops").Bool(w.Cops ?? true).ToArray();
        });

        Define("SetNetEventLimit", (ResourceVm vm, ref MpReader a) =>
        {
            string name = a.ReadString();
            if (a.End || a.NextIsNil) { if (_limits.Remove(name)) _s.Limiter.ForgetEvent(name); return MpWriter.One(true); }
            double often = a.ReadNumber();
            if (name.Length == 0 || !(often > 0)) throw new ScriptCallException("SetNetEventLimit: the name of an event, and how many times each second");
            often = Math.Min(often, MostEventsPerSecond);
            int burst = a.End || a.NextIsNil ? (int)Math.Ceiling(often * 2) : (int)Math.Clamp(a.ReadNumber(), 1, MostEventsPerSecond * 2);
            if (a is { End: false, NextIsNil: true }) a.ReadRaw();
            int bytes = a.End || a.NextIsNil ? EventRateLimiter.MaxEventBytes : (int)Math.Clamp(a.ReadNumber(), 1, EventRateLimiter.MaxEventBytes);
            _s.Limiter.ConfigureEvent(name, new EventRatePolicy(often, Math.Max(1, burst), bytes));
            _limits[name] = vm.Instance;
            return MpWriter.One(true);
        });
        Define("GetRandomToken", (ResourceVm _, ref MpReader a) =>
            MpWriter.One(RandomNumberGenerator.GetString(TokenLetters, a.End || a.NextIsNil ? 32 : (int)Math.Clamp(a.ReadNumber(), 8, 256))));
        Define("GetResourceUsage", (ResourceVm vm, ref MpReader a) =>
        {
            string name = a.End || a.NextIsNil ? vm.Name : a.ReadString();
            if (Find(name) is not { } r) return MpWriter.OneRaw(MpWriter.Nil);
            ResourceUsage u = UsageOf(r);
            return new MpWriter().Array(1).Map(5).Text("cpu").Number(u.CpuMs).Text("memory").Int((long)(u.MemoryBytes >> 10)).Text("threads").Int(u.Threads)
                .Text("cuts").Int(u.Cuts).Text("errors").Int(u.Errors).ToArray();
        });
    }

    private void LimitsWithout(uint instance)
    {
        foreach (string name in _limits.Where(l => l.Value == instance).Select(l => l.Key).ToArray()) { _limits.Remove(name); _s.Limiter.ForgetEvent(name); }
    }

    /// <summary>What all of them spend, the one that works most first. From the thread of the scripts.</summary>
    public IReadOnlyList<ResourceUsage> Usage() => [.. _running.Select(UsageOf).OrderByDescending(u => u.CpuMs).ThenByDescending(u => u.MemoryBytes)];

    private ResourceUsage UsageOf(Running r)
    {
        ResourceVmStats s = r.Vm.Stats();
        (long at, ulong cpu) = r.Spent.Count > 0 ? r.Spent.Peek() : (_clock.ElapsedMilliseconds, s.CpuUs);
        long passed = Math.Max(UsageEveryMs, _clock.ElapsedMilliseconds - at);
        return new ResourceUsage(r.Vm.Name, Math.Round((s.CpuUs - cpu) / (double)passed, 2), s.MemoryBytes, s.PeakMemoryBytes, s.Threads, s.Cuts, s.Errors);
    }

    /// <summary>Notes what each one has spent, once a second, to be able to say how much it is now and not since it started.</summary>
    private void NoteUsage()
    {
        long now = _clock.ElapsedMilliseconds;
        if (now - _usageAt < UsageEveryMs) return;
        _usageAt = now;
        foreach (Running r in _running)
        {
            r.Spent.Enqueue((now, r.Vm.Stats().CpuUs));
            while (r.Spent.Count > 1 && now - r.Spent.ElementAt(1).At >= UsageWindowMs) r.Spent.Dequeue();
        }
    }
}
