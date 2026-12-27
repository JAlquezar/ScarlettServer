namespace ScarlettServer.Services.Net;

/// <summary>
/// Times per second that each game tells how it goes, at most: a game never tells anything more often than it draws.
/// Cars are the ones that players drive and the fast traffic. Traffic is the rest, with the pedestrians.
/// </summary>
public readonly record struct SyncRates(int Foot, int Cars, int Traffic)
{
    /// <summary>Below this the copies cannot tell a slow pace from a stop.</summary>
    public const int Least = 5;
    public const int Most = 60, MostTraffic = 30;

    public static readonly SyncRates Normal = new(40, 20, 10);

    public static IReadOnlyList<(string Name, SyncRates Rates)> Presets { get; } =
        [("low", new(20, 10, 5)), ("normal", Normal), ("high", new(60, 30, 15)), ("max", new(60, 60, 30))];

    /// <summary>Zero, like in a file that does not have them, means the normal ones.</summary>
    public SyncRates Valid => new(
        Fit(Foot, Normal.Foot, Most), Fit(Cars, Normal.Cars, Most), Fit(Traffic, Normal.Traffic, MostTraffic));

    /// <summary>How many times more than usual there is to send. Never less than one.</summary>
    public double Load => Math.Max(1, Math.Max((double)Foot / Normal.Foot, Math.Max((double)Cars / Normal.Cars, (double)Traffic / Normal.Traffic)));

    /// <summary>The same with one of them changed, or a preset. Null when there is nothing with that name.</summary>
    public SyncRates? With(string name, int hz) => name.ToLowerInvariant() switch
    {
        "foot" => (this with { Foot = hz }).Valid,
        "cars" => (this with { Cars = hz }).Valid,
        "traffic" => (this with { Traffic = hz }).Valid,
        _ => null,
    };

    public static SyncRates? Preset(string name)
    {
        foreach ((string preset, SyncRates rates) in Presets)
            if (preset.Equals(name, StringComparison.OrdinalIgnoreCase)) return rates;
        return null;
    }

    public override string ToString() => $"on foot {Foot} Hz, cars {Cars} Hz, traffic and NPCs {Traffic} Hz";

    private static int Fit(int hz, int normal, int most) => hz <= 0 ? normal : Math.Clamp(hz, Least, most);
}
