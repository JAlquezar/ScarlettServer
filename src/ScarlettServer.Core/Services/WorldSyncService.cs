using System.Collections.Concurrent;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed record EntitySyncState(
    string PlayerId,
    double X,
    double Y,
    double Z,
    double Heading,
    string VehicleModel,
    double Speed,
    DateTimeOffset UpdatedUtc,
    int Seat = -1,
    uint VehicleNetId = 0);

public sealed record WorldStateSnapshot(
    string Weather,
    int GameHour,
    int GameMinute,
    int TimeScale,
    long TickCount,
    IReadOnlyList<EntitySyncState> Entities,
    string GameMode = "freeroam",
    bool FriendlyFire = true,
    double ScopeRadiusMeters = 350.0,
    double TrafficDensity = 1.0,
    double PedDensity = 1.0,
    bool RandomCops = true,
    bool SharedAmbient = true,
    bool VoiceEnabled = true,
    double VoiceProximityMeters = 35.0,
    bool LiveMenus = false);

public sealed record PlayerScore(string Player, int Kills, int Deaths);

/// <summary>
/// Server-authoritative real-time world state manager (weather, game clock, mode/FF/scope rules,
/// and active entity positions) synchronized via ScarlettUdpRelay and HTTP /api/world/* endpoints.
/// </summary>
public sealed class WorldSyncService
{
    public static readonly string[] ValidWeathers =
        ["clear", "clouds", "rain", "thunder", "fog", "sunset", "sunny", "overcast", "drizzle", "hurricane"];

    /// <summary>The names of GTA V, for whoever comes from FiveM. The same pairs as GameWeather.h of the plugin; this game has no snow.</summary>
    private static readonly Dictionary<string, string> GtaVWeathers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["extrasunny"] = "sunny", ["neutral"] = "clear", ["smog"] = "overcast", ["foggy"] = "fog", ["clearing"] = "drizzle", ["halloween"] = "fog",
        ["snow"] = "overcast", ["snowlight"] = "overcast", ["xmas"] = "overcast", ["blizzard"] = "hurricane",
    };

    /// <summary>The weather of that name, also by the one of GTA V. Nothing if the game has none like it.</summary>
    public static string? WeatherOf(string? name)
    {
        string clean = (name ?? "").Trim().ToLowerInvariant();
        return ValidWeathers.Contains(clean) ? clean : GtaVWeathers.GetValueOrDefault(clean);
    }

    public static readonly string[] ValidGameModes =
        ["freeroam", "roleplay", "deathmatch", "race"];

    private static readonly JsonSerializerOptions CompactJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly ConcurrentDictionary<string, EntitySyncState> _entities = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (int Kills, int Deaths)> _scores = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _recentKills = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _clockGate = new();
    private string _weather = "clear";
    private int _gameHour = 12;
    private int _gameMinute;
    private int _timeScale = 1;
    private string _gameMode = "freeroam";
    private bool _friendlyFire = true;
    private double _scopeRadiusMeters = 350.0;
    private double _trafficDensity = 1.0;
    private double _pedDensity = 1.0;
    private bool _randomCops = true;
    private bool _sharedAmbient = true;
    private bool _voiceEnabled = true;
    private double _voiceProximityMeters = 35.0;
    private bool _liveMenus;
    private long _tickCount;
    private DateTimeOffset _lastClockTickUtc = DateTimeOffset.UtcNow;
    private TimeSpan _clockDue;  // time of the game that has gone and the clock does not show yet

    public string GameMode { get { lock (_clockGate) return _gameMode; } }
    public bool FriendlyFire { get { lock (_clockGate) return _friendlyFire; } }
    public double ScopeRadiusMeters { get { lock (_clockGate) return _scopeRadiusMeters; } }
    public double TrafficDensity { get { lock (_clockGate) return _trafficDensity; } }
    public double PedDensity { get { lock (_clockGate) return _pedDensity; } }
    public bool RandomCops { get { lock (_clockGate) return _randomCops; } }
    public bool SharedAmbient { get { lock (_clockGate) return _sharedAmbient; } }
    public bool VoiceEnabled { get { lock (_clockGate) return _voiceEnabled; } }
    public double VoiceProximityMeters { get { lock (_clockGate) return _voiceProximityMeters; } }
    public bool LiveMenus
    {
        get { lock (_clockGate) return _liveMenus; }
        set { lock (_clockGate) { _liveMenus = value; _tickCount++; } }
    }
    public bool IsPvpAllowed { get { lock (_clockGate) return _friendlyFire || string.Equals(_gameMode, "deathmatch", StringComparison.OrdinalIgnoreCase); } }

    public void SetRules(string? gameMode, bool friendlyFire, double scopeRadiusMeters)
    {
        lock (_clockGate)
        {
            string clean = (gameMode ?? "freeroam").Trim().ToLowerInvariant();
            _gameMode = ValidGameModes.Contains(clean) ? clean : "freeroam";
            _friendlyFire = friendlyFire;
            _scopeRadiusMeters = scopeRadiusMeters <= 0 ? 0.0 : Math.Clamp(scopeRadiusMeters, 50.0, 5000.0);
            _tickCount++;
        }
    }

    public void SetPopulation(double trafficDensity, double pedDensity, bool randomCops, bool? sharedAmbient = null)
    {
        lock (_clockGate)
        {
            _trafficDensity = Math.Clamp(double.IsFinite(trafficDensity) ? trafficDensity : 1.0, 0.0, 1.5);
            _pedDensity = Math.Clamp(double.IsFinite(pedDensity) ? pedDensity : 1.0, 0.0, 1.5);
            _randomCops = randomCops;
            if (sharedAmbient.HasValue)
                _sharedAmbient = sharedAmbient.Value;
            _tickCount++;
        }
    }

    public void SetSharedAmbient(bool enabled)
    {
        lock (_clockGate)
        {
            _sharedAmbient = enabled;
            _tickCount++;
        }
    }

    public void SetVoice(bool enabled, double proximityMeters)
    {
        lock (_clockGate)
        {
            _voiceEnabled = enabled;
            _voiceProximityMeters = Math.Clamp(double.IsFinite(proximityMeters) ? proximityMeters : 35.0, 10.0, 120.0);
            _tickCount++;
        }
    }

    /// <summary>The same hour and minute keep the part of the minute that has gone: a change of weather does not stop the clock.</summary>
    public void SetEnvironment(string? weather, int hour, int minute, int timeScale, DateTimeOffset? now = null)
    {
        lock (_clockGate)
        {
            CountClockUnlocked(now ?? DateTimeOffset.UtcNow);
            _weather = WeatherOf(weather) ?? "clear";
            (hour, minute) = (Math.Clamp(hour, 0, 23), Math.Clamp(minute, 0, 59));
            if ((hour, minute) != (_gameHour, _gameMinute)) _clockDue = TimeSpan.Zero;
            (_gameHour, _gameMinute) = (hour, minute);
            _timeScale = Math.Clamp(timeScale, 0, 60);
            _tickCount++;
        }
    }

    /// <summary>Gives the clock the whole minutes that are due. What is left waits for the next time: with a scale of 1, a minute takes a minute.</summary>
    public void AdvanceClockIfDue(DateTimeOffset? now = null)
    {
        lock (_clockGate)
        {
            CountClockUnlocked(now ?? DateTimeOffset.UtcNow);
            long minutes = _clockDue.Ticks / TimeSpan.TicksPerMinute;
            if (minutes <= 0 || _timeScale <= 0) return;

            _clockDue -= TimeSpan.FromTicks(minutes * TimeSpan.TicksPerMinute);
            int totalMin = (int)((_gameHour * 60 + _gameMinute + minutes) % (24 * 60));
            _gameHour = totalMin / 60;
            _gameMinute = totalMin % 60;
            _tickCount++;
        }
    }

    /// <summary>The time that the server was stopped does not count.</summary>
    public void StartClock(DateTimeOffset? now = null)
    {
        lock (_clockGate) (_lastClockTickUtc, _clockDue) = (now ?? DateTimeOffset.UtcNow, TimeSpan.Zero);
    }

    /// <summary>The time of the game in this moment, also between two of its minutes.</summary>
    public (int Hour, int Minute, int Second) ClockAt(DateTimeOffset? now = null)
    {
        lock (_clockGate)
        {
            TimeSpan since = (now ?? DateTimeOffset.UtcNow) - _lastClockTickUtc;
            TimeSpan time = new TimeSpan(_gameHour, _gameMinute, 0) + _clockDue + (since > TimeSpan.Zero ? since * _timeScale : TimeSpan.Zero);
            return (time.Hours, time.Minutes, time.Seconds);
        }
    }

    private void CountClockUnlocked(DateTimeOffset now)
    {
        if (now > _lastClockTickUtc) _clockDue += (now - _lastClockTickUtc) * _timeScale;
        _lastClockTickUtc = now;
    }

    public void UpsertEntityState(
        string playerId,
        double x,
        double y,
        double z,
        double heading = 0,
        string? vehicleModel = null,
        double speed = 0,
        int seat = -1,
        uint vehicleNetId = 0)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return;

        string id = playerId.Trim();
        EntitySyncState state = _entities[id] = new EntitySyncState(
            id,
            Math.Round(x, 2),
            Math.Round(y, 2),
            Math.Round(z, 2),
            Math.Round(heading, 2),
            string.IsNullOrWhiteSpace(vehicleModel) ? "" : vehicleModel.Trim(),
            Math.Round(speed, 2),
            DateTimeOffset.UtcNow,
            seat,
            vehicleNetId);
        Moved?.Invoke(state);
    }

    /// <summary>Called with every position that arrives, on the thread that received it.</summary>
    public Action<EntitySyncState>? Moved { get; set; }

    public static (int Seat, uint VehicleNetId) ParseSeatAndNetId(string[] parts)
    {
        int seat = -1;
        uint netId = 0;
        if (parts.Length >= 18 && int.TryParse(parts[17], out int parsedSeat))
            seat = parsedSeat;
        if (parts.Length >= 19 && !string.IsNullOrWhiteSpace(parts[18]))
        {
            string raw = parts[18].Trim();
            if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                uint.TryParse(raw[2..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out netId);
            else
                uint.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out netId);
        }
        return (seat, netId);
    }

    public void RemoveEntity(string playerId)
    {
        if (!string.IsNullOrWhiteSpace(playerId))
            _entities.TryRemove(playerId.Trim(), out _);
    }

    public int PruneStaleEntities()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-45);
        foreach (var kv in _entities)
        {
            if (kv.Value.UpdatedUtc < cutoff)
                _entities.TryRemove(kv.Key, out _);
        }
        return _entities.Count;
    }

    public WorldStateSnapshot GetSnapshot()
    {
        PruneStaleEntities();
        lock (_clockGate)
        {
            return new WorldStateSnapshot(
                _weather,
                _gameHour,
                _gameMinute,
                _timeScale,
                _tickCount,
                _entities.Values.OrderBy(e => e.PlayerId).ToList(),
                _gameMode,
                _friendlyFire,
                _scopeRadiusMeters,
                _trafficDensity,
                _pedDensity,
                _randomCops,
                _sharedAmbient,
                _voiceEnabled,
                _voiceProximityMeters,
                _liveMenus);
        }
    }

    public string SerializeCompactState()
    {
        WorldStateSnapshot snap = GetSnapshot();
        return JsonSerializer.Serialize(new
        {
            weather = snap.Weather,
            hour = snap.GameHour,
            minute = snap.GameMinute,
            timeScale = snap.TimeScale,
            tick = snap.TickCount,
            entities = snap.Entities.Count,
            gameMode = snap.GameMode,
            friendlyFire = snap.FriendlyFire,
            scope = snap.ScopeRadiusMeters,
            trafficDensity = snap.TrafficDensity,
            pedDensity = snap.PedDensity,
            randomCops = snap.RandomCops,
            sharedAmbient = snap.SharedAmbient,
            voiceEnabled = snap.VoiceEnabled,
            voiceRange = snap.VoiceProximityMeters,
            liveMenus = snap.LiveMenus ? true : (bool?)null,  // left out while it is off
        }, CompactJson);
    }

    public bool RecordKill(string killer, string victim)
    {
        string k = (killer ?? "").Trim();
        string v = (victim ?? "").Trim();
        if (string.IsNullOrEmpty(k) || string.IsNullOrEmpty(v) || string.Equals(k, v, StringComparison.OrdinalIgnoreCase))
            return false;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        string sig = $"{k.ToLowerInvariant()}>{v.ToLowerInvariant()}";
        bool recorded = false;
        lock (_clockGate)
        {
            if (_recentKills.TryGetValue(sig, out DateTimeOffset last) && (now - last).TotalSeconds < 2.0)
                return false;

            _recentKills[sig] = now;
            (int kk, int kd) = _scores.GetOrAdd(k, _ => (0, 0));
            _scores[k] = (kk + 1, kd);
            (int vk, int vd) = _scores.GetOrAdd(v, _ => (0, 0));
            _scores[v] = (vk, vd + 1);
            recorded = true;
        }
        return recorded;
    }

    public IReadOnlyList<PlayerScore> GetScoreboardSummary()
    {
        lock (_clockGate)
        {
            return _scores
                .Select(kv => new PlayerScore(kv.Key, kv.Value.Kills, kv.Value.Deaths))
                .OrderByDescending(s => s.Kills)
                .ThenBy(s => s.Deaths)
                .ToList();
        }
    }
}
