using ScarlettServer.Services.Database;

namespace ScarlettServer.Services;

/// <summary>The settings that resources read with GetConvar, from the console: /set and /setr, as they are written in server.cfg.</summary>
public sealed partial class ServerApiHost
{
    /// <summary>Written with these words inside, a value is not shown: the console goes to the logs, and the logs go to other people.</summary>
    private static readonly string[] Private = ["password", "secret", "token", "key", "webhook", "connection"];

    /// <summary>What it is now, or null when nobody has given it a value.</summary>
    public string? SettingShown(string name) =>
        !_serverConvars.TryGetValue(name, out var set) ? null : Private.Any(p => name.Contains(p, StringComparison.OrdinalIgnoreCase)) ? "(hidden)" : $"\"{set.Value}\"{(set.Replicated ? " (the players know it)" : "")}";

    /// <summary>Until the server closes, as in FiveM: what has to stay is written in server.cfg. False when it cannot be shared.</summary>
    public bool ChangeSetting(string name, string value, bool shared)
    {
        if (shared && name.Equals(DatabaseService.AddressSetting, StringComparison.OrdinalIgnoreCase)) return false;  // it has a password inside
        bool replicated = shared || (_serverConvars.TryGetValue(name, out var before) && before.Replicated);
        _serverConvars[name] = (value, replicated);
        if (_world is { } world) world.Post(() => world.SetConvar(name, value, replicated));
        return true;
    }
}
