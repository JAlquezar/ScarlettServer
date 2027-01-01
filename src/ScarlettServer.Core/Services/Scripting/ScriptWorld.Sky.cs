using System;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

public sealed partial record ScriptWorldServices
{
    /// <summary>Hour, minute, and the scale if it changes.</summary>
    public Action<int, int, int?> SetClock { get; init; } = (_, _, _) => { };
    public Func<(string Name, bool Cycling)> Weather { get; init; } = () => ("clear", false);
    /// <summary>A weather or "cycle", and how long it takes. Null: the one of the owner.</summary>
    public Action<string?, int> LendWeather { get; init; } = (_, _) => { };
}

/// <summary>The weather and the time of everybody, from the resources of the server.</summary>
public sealed partial class ScriptWorld
{
    private const double MostWeatherSeconds = 600;
    private string? _weatherAskedBy, _weatherSaid;

    private void DefineSky()
    {
        // (name, seconds). "cycle": it changes by itself. Without a name this resource no longer says what weather there is.
        Define("ScarlettSetWeather", (ResourceVm vm, ref MpReader a) =>
        {
            bool none = a.End || a.NextIsNil;
            string? setting = none ? null : WorldSyncService.WeatherSettingOf(a.ReadString());
            if (!none && setting is null) return MpWriter.One(false);
            if (none && _weatherAskedBy != vm.Name) return MpWriter.One(true);
            double seconds = a.End || a.NextIsNil ? LiveWeather.AskedMs / 1000.0 : a.ReadNumber();
            if (!double.IsFinite(seconds)) return MpWriter.One(false);
            _weatherAskedBy = none ? null : vm.Name;
            _s.LendWeather(setting, (int)(Math.Clamp(seconds, 0, MostWeatherSeconds) * 1000));
            return MpWriter.One(true);
        });
        // The one that there is or that is coming, and whether it changes by itself.
        Define("ScarlettGetWeather", (ResourceVm _, ref MpReader _) => { (string name, bool cycling) = _s.Weather(); return new MpWriter().Array(2).Text(name).Bool(cycling).ToArray(); });
        // (hour, minute, scale). The scale is how many minutes of the game there are in a real one; 0 stops the clock.
        Define("ScarlettSetTime", (ResourceVm vm, ref MpReader a) =>
        {
            double hour = a.ReadNumber(), minute = a.End || a.NextIsNil ? 0 : a.ReadNumber(), scale = a.End || a.NextIsNil ? -1 : a.ReadNumber();
            if (!(hour is >= 0 and < 24) || !(minute is >= 0 and < 60) || !(scale is -1 or (>= 0 and <= 60)) || !MayOrder(vm, "time", "ScarlettSetTime")) return MpWriter.One(false);
            _s.SetClock((int)hour, (int)minute, scale < 0 ? null : (int)scale);
            return MpWriter.One(true);
        });
    }

    private void TellWeather()
    {
        string now = _s.Weather().Name;
        string? before = _weatherSaid;
        if (now == before) return;
        _weatherSaid = now;
        if (before is not null) Emit("scarlett:weatherChanged", new MpWriter().Array(2).Text(now).Text(before).ToArray());
    }

    private void SkyWithout(string resource)
    {
        if (_weatherAskedBy != resource) return;
        _weatherAskedBy = null;
        _s.LendWeather(null, LiveWeather.AskedMs);
    }
}
