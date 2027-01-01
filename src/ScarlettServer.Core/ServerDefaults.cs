using System.Collections.Concurrent;
using System.IO;
using ScarlettServer.Services;

namespace ScarlettServer;

/// <summary>
/// Everything is on from the start. A file written before that decision has every option in it, as "off", and nobody chose it:
/// the first time that it is read they are turned on, a mark stays in the file, and from there on what the owner turns off is respected.
/// </summary>
public static class ServerDefaults
{
    /// <summary>1: synchronization, traffic, resources and record on by default (Server v2.5.30). 2: free or roleplay is asked, only to the new ones.
    /// 3: a day takes two hours. It always had, because with the 1 of before the clock went twelve times faster than it said.
    /// 4: the weather changes by itself.</summary>
    public const int Version = 4;

    private static readonly ConcurrentDictionary<string, string> Notices = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True when something of the file has to change.</summary>
    public static bool Upgrade(ServerConfig config, string path)
    {
        if (config.DefaultsVersion >= Version) return false;
        config.ModeChosen = true;
        if (config.DefaultsVersion < 3 && config.TimeScale == 1) config.TimeScale = new ServerConfig().TimeScale;
        if (config.Weather == "clear") config.Weather = new ServerConfig().Weather;
        var now = new List<string>();
        if (config.DefaultsVersion >= 1) { config.DefaultsVersion = Version; return true; }
        Turn(config.EntityAuthority != EntityAuthorityOption.All, "/entities all", () => config.EntityAuthority = EntityAuthorityOption.All);
        Turn(!config.FullSync, "/fullsync on", () => config.FullSync = true);
        Turn(!config.ClientScripts, "/clientscripts on", () => config.ClientScripts = true);
        Turn(!config.NetBatching, "/netbatch on", () => config.NetBatching = true);
        Turn(!config.LiveMenus, "/livemenus on", () => config.LiveMenus = true);
        Turn(!AntiCheatOption.IsRecording(config.AntiCheat), "/anticheat record", () => config.AntiCheat = AntiCheatOption.Record);
        config.DefaultsVersion = Version;
        if (now.Count > 0) Notices[Path.GetFullPath(path)] = string.Join(", ", now);
        return true;

        void Turn(bool wasOff, string command, Action turnOn)
        {
            if (!wasOff) return;
            turnOn();
            now.Add(command);
        }
    }

    /// <summary>What was turned on in that file, once. The window reads the file several times before the server starts.</summary>
    public static string? TakeNotice(string? path) =>
        Notices.TryRemove(Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? ServerConfigStore.DefaultPath : path), out string? text) ? text : null;
}
