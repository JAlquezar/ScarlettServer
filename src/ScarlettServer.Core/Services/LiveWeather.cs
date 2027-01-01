using System;

namespace ScarlettServer.Services;

/// <summary>
/// The weather of the server: one that somebody chose, or one that changes by itself. From one to the next it goes little by little, and
/// whoever asks is told how far it is, so that the one who comes in halfway sees the same as the rest.
/// </summary>
public sealed class LiveWeather(Func<double>? chance = null)
{
    /// <summary>In the options, instead of the name of a weather: it changes by itself.</summary>
    public const string Cycle = "cycle";
    /// <summary>What this game takes by itself from one to the next (0x06159B90).</summary>
    public const int OwnMs = 45_000;
    /// <summary>When somebody asks for one, they are waiting to see it.</summary>
    public const int AskedMs = 10_000, MostMs = 600_000;

    /// <summary>From the best to the worst. It goes step by step: there is no storm in a clear sky.</summary>
    private static readonly string[] Steps = ["sunny", "clear", "clouds", "overcast", "drizzle", "rain", "thunder"];
    private const int FirstWet = 4;

    private readonly Func<double> _chance = chance ?? Random.Shared.NextDouble;
    private string _from = "clear";
    private DateTimeOffset _since, _nextUtc;
    private int _overMs;

    /// <summary>The one that there is, or the one that is coming.</summary>
    public string Now { get; private set; } = "clear";
    public bool Cycling { get; private set; }
    /// <summary>What was asked for.</summary>
    public string Setting => Cycling ? Cycle : Now;

    /// <param name="setting">A weather of WorldSyncService.ValidWeathers, or "cycle".</param>
    public void Ask(string setting, int overMs, DateTimeOffset now)
    {
        bool cycle = setting == Cycle;
        if (cycle && !Cycling) _nextUtc = now + Lasts(Now) / 2;
        Cycling = cycle;
        if (!cycle) Turn(setting, overMs, now);
    }

    /// <returns>Whether it began to change.</returns>
    public bool Step(int hour, DateTimeOffset now)
    {
        if (!Cycling || now < _nextUtc) return false;
        string to = After(Now, hour);
        _nextUtc = now + Lasts(to);
        if (to == Now) return false;
        Turn(to, OwnMs, now);
        return true;
    }

    /// <summary>The one that it comes from, for how long, and how long it takes. Nothing when it is not changing.</summary>
    public (string From, int Ms, int OverMs)? ChangeAt(DateTimeOffset now)
    {
        double ms = Math.Max(0, (now - _since).TotalMilliseconds);
        return ms < _overMs ? (_from, (int)ms, _overMs) : null;
    }

    private void Turn(string to, int overMs, DateTimeOffset now)
    {
        if (to != Now) (_from, Now, _since, _overMs) = (Now, to, now, Math.Clamp(overMs, 0, MostMs));
        else if (overMs <= 0) _overMs = 0;
    }

    private string After(string weather, int hour)
    {
        int at = Array.IndexOf(Steps, weather);
        if (at < 0) return "clouds";
        // The fog comes at dawn, and with the sky covered.
        if (at is 2 or 3 && hour is >= 4 and < 9 && _chance() < 0.35) return "fog";
        // The worse it is, the more likely that it gets better.
        bool better = _chance() < 0.38 + 0.07 * at;
        return Steps[Math.Clamp(better ? at - 1 : at + 1, 0, Steps.Length - 1)];
    }

    /// <summary>From 10 to 20 minutes, and half of that with water or fog.</summary>
    private TimeSpan Lasts(string weather)
    {
        double minutes = 10 + 10 * _chance();
        return TimeSpan.FromMinutes(Array.IndexOf(Steps, weather) is >= 0 and < FirstWet ? minutes : minutes / 2);
    }
}
