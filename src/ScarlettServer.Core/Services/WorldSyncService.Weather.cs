using System;
using System.Collections.Generic;
using System.Linq;

namespace ScarlettServer.Services;

/// <summary>The weather of the world: the names, who asked for it and when it changes.</summary>
public sealed partial class WorldSyncService
{
    public static readonly string[] ValidWeathers =
        ["clear", "clouds", "rain", "thunder", "fog", "sunset", "sunny", "overcast", "drizzle", "hurricane"];
    /// <summary>What the owner may write: one of them, or that it changes by itself.</summary>
    public static readonly string[] WeatherSettings = [.. ValidWeathers, LiveWeather.Cycle];

    /// <summary>The names of GTA V, for whoever comes from FiveM. The same pairs as GameWeather.h of the plugin; this game has no snow.</summary>
    private static readonly Dictionary<string, string> GtaVWeathers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["extrasunny"] = "sunny", ["neutral"] = "clear", ["smog"] = "overcast", ["foggy"] = "fog", ["clearing"] = "drizzle", ["halloween"] = "fog",
        ["snow"] = "overcast", ["snowlight"] = "overcast", ["xmas"] = "overcast", ["blizzard"] = "hurricane",
    };

    private readonly LiveWeather _sky = new();
    /// <summary>What the owner says. A resource may ask for another one while it runs.</summary>
    private string _ownerWeather = "clear";

    /// <summary>The weather of that name, also by the one of GTA V. Nothing if the game has none like it.</summary>
    public static string? WeatherOf(string? name)
    {
        string clean = (name ?? "").Trim().ToLowerInvariant();
        return ValidWeathers.Contains(clean) ? clean : GtaVWeathers.GetValueOrDefault(clean);
    }

    /// <summary>The same, and also "cycle".</summary>
    public static string? WeatherSettingOf(string? name) =>
        string.Equals((name ?? "").Trim(), LiveWeather.Cycle, StringComparison.OrdinalIgnoreCase) ? LiveWeather.Cycle : WeatherOf(name);

    /// <summary>The owner asks for a weather, or for the one that changes by itself.</summary>
    public void SetWeather(string setting, int overMs = LiveWeather.AskedMs, DateTimeOffset? now = null)
    {
        lock (_clockGate)
        {
            _ownerWeather = WeatherSettingOf(setting) ?? "clear";
            _sky.Ask(_ownerWeather, overMs, now ?? DateTimeOffset.UtcNow);
            _tickCount++;
        }
    }

    /// <summary>A resource asks for one. Null: the one of the owner again.</summary>
    public void LendWeather(string? setting, int overMs = LiveWeather.AskedMs, DateTimeOffset? now = null)
    {
        lock (_clockGate)
        {
            _sky.Ask(WeatherSettingOf(setting) ?? _ownerWeather, overMs, now ?? DateTimeOffset.UtcNow);
            _tickCount++;
        }
    }

    /// <summary>The weather that there is or that is coming, and whether it changes by itself.</summary>
    public (string Name, bool Cycling) WeatherNow { get { lock (_clockGate) return (_sky.Now, _sky.Cycling); } }

    public void SetClock(int hour, int minute, int? scale, DateTimeOffset? now = null)
    {
        lock (_clockGate) SetEnvironment(_ownerWeather, hour, minute, scale ?? _timeScale, now);
    }

    public bool AdvanceWeatherIfDue(DateTimeOffset? now = null)
    {
        lock (_clockGate)
        {
            if (!_sky.Step(_gameHour, now ?? DateTimeOffset.UtcNow)) return false;
            _tickCount++;
            return true;
        }
    }
}
