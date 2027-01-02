using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ScarlettServer.Services.Hosting;

/// <summary>
/// A server that lives in the computer of somebody else, next to the ones of other people. Its owner changes all of their game, and nothing of the
/// computer: where it listens, with which hub it talks, which programs it opens and what it may ask inside that network. The program that
/// runs the servers says so with SCARLETT_HOSTED=1. See _docs: hosting.
/// </summary>
public sealed class HostedMode
{
    public int MostPlayers { get; init; } = 32;
    public int MostBackups { get; init; } = 7;
    public int MostMbps { get; init; } = 200;
    /// <summary>Empty for the hub of always.</summary>
    public string Hub { get; init; } = "";
    /// <summary>What whoever runs the servers signed for this place, so that the hub knows that it is one of theirs: they all come from the same address. It is of no use anywhere else.</summary>
    public string Pass { get; init; } = "";
    public const string PassHeader = "X-Scarlett-Hosted";
    /// <summary>Only whoever runs the servers knows it. With it the addresses of the players are hidden from the owner.</summary>
    public string VeilKey { get; init; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    /// <summary>What the owner cannot change, and what it is. The rest of the locked ones are the ones with which it started.</summary>
    private Dictionary<string, object> Fixed => new(StringComparer.OrdinalIgnoreCase)
    {
        [nameof(ServerConfig.TransportMode)] = "native-udp",
        [nameof(ServerConfig.RelayExePath)] = "",
        [nameof(ServerConfig.OpenPorts)] = false,
        [nameof(ServerConfig.OnePort)] = true,
        [nameof(ServerConfig.InviteCode)] = false,
        [nameof(ServerConfig.StunServers)] = "",
        [nameof(ServerConfig.EnableMasterDirectory)] = false,
        [nameof(ServerConfig.MasterServerUrl)] = Hub,
        [nameof(ServerConfig.HubPublicKeyHex)] = "",
        [nameof(ServerConfig.EnableLanDiscovery)] = false,
        [nameof(ServerConfig.LanDiscoveryPort)] = 27029,
        [nameof(ServerConfig.RconEnabled)] = false,
        [nameof(ServerConfig.RconPassword)] = "",
        [nameof(ServerConfig.RconBindAddress)] = "127.0.0.1",
        [nameof(ServerConfig.RconPort)] = 27021,
        [nameof(ServerConfig.WebAllow)] = "",
        [nameof(ServerConfig.AllowLegacyTextProtocol)] = false,
        [nameof(ServerConfig.AutoCheckUpdates)] = false,
    };

    /// <summary>They come from whoever runs the servers, each time that it starts.</summary>
    private static readonly string[] AsItStarted = [nameof(ServerConfig.InfoPort), nameof(ServerConfig.RelayPort), nameof(ServerConfig.PublicHost), nameof(ServerConfig.AdminApiKey), nameof(ServerConfig.ServerId)];

    /// <summary>These orders are about the computer, or need something that is not here.</summary>
    private static readonly string[] NotHere = ["web", "ports", "oneport", "invite", "netcut", "stop"];

    private Dictionary<string, object?>? _start;

    public static HostedMode? FromEnvironment(Func<string, string?>? read = null)
    {
        read ??= Environment.GetEnvironmentVariable;
        if (read("SCARLETT_HOSTED") is not ("1" or "true")) return null;
        int Number(string name, int usual, int most) => int.TryParse(read(name), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0 ? Math.Min(n, most) : usual;
        return new HostedMode
        {
            MostPlayers = Number("SCARLETT_HOSTED_PLAYERS", 16, 256),
            MostBackups = Number("SCARLETT_HOSTED_BACKUPS", 3, 100),
            MostMbps = Number("SCARLETT_HOSTED_MBPS", 100, 10_000),
            Hub = (read("SCARLETT_HOSTED_HUB") ?? "").Trim(),
            Pass = (read("SCARLETT_HOSTED_PASS") ?? "").Trim(),
            VeilKey = new[] { read("SCARLETT_HOSTED_VEIL"), read("SCARLETT_ADMIN_KEY") }.FirstOrDefault(k => !string.IsNullOrWhiteSpace(k)) ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
        };
    }

    /// <summary>It only has the program for its files and its settings: nobody can play. See <see cref="ServerApiHost.StartForMaintenance"/>.</summary>
    public static bool IsMaintenance(Func<string, string?>? read = null) => (read ?? Environment.GetEnvironmentVariable)("SCARLETT_MAINTENANCE") is "1" or "true";

    public bool IsLocked(string setting) => Fixed.ContainsKey(setting) || AsItStarted.Contains(setting, StringComparer.OrdinalIgnoreCase);

    /// <summary>The most that this server may have of something, or null when it is the one of always.</summary>
    public double? MostOf(string setting) => setting switch
    {
        nameof(ServerConfig.MaxPlayers) => MostPlayers,
        nameof(ServerConfig.BackupRetentionCount) => MostBackups,
        nameof(ServerConfig.DownloadTotalMbps) or nameof(ServerConfig.DownloadClientMbps) => MostMbps,
        _ => null,
    };

    /// <summary>
    /// Puts back what the owner cannot change. Everything that changes a setting passes by here, also the console, a script, a backup that
    /// is restored and a file that was written by hand.
    /// </summary>
    /// <returns>What was not as it has to be.</returns>
    public IReadOnlyList<string> Apply(ServerConfig config)
    {
        var changed = new List<string>();
        _start ??= AsItStarted.ToDictionary(n => n, n => ServerConfigCheck.Settings[n].GetValue(config));
        foreach ((string name, object? value) in Fixed.Select(f => (f.Key, (object?)f.Value)).Concat(_start.Select(s => (s.Key, s.Value)))) Put(name, value);
        Put(nameof(ServerConfig.MaxPlayers), Math.Clamp(config.MaxPlayers, 1, MostPlayers));
        Put(nameof(ServerConfig.BackupRetentionCount), Math.Clamp(config.BackupRetentionCount, 1, MostBackups));
        Put(nameof(ServerConfig.DownloadTotalMbps), config.DownloadTotalMbps is > 0 and var all ? Math.Min(all, MostMbps) : MostMbps);  // zero is "no limit"
        Put(nameof(ServerConfig.DownloadClientMbps), config.DownloadClientMbps is > 0 and var each ? Math.Min(each, MostMbps) : MostMbps);
        if (config.DiscordWebhookUrl.Length > 0 && !IsDiscord(config.DiscordWebhookUrl)) Put(nameof(ServerConfig.DiscordWebhookUrl), "");
        return changed;

        void Put(string name, object? value)
        {
            var setting = ServerConfigCheck.Settings[name];
            if (Equals(setting.GetValue(config), value)) return;
            setting.SetValue(config, value);
            changed.Add(name);
        }
    }

    /// <summary>The settings that leave this computer, in a backup that the owner takes home: with what any new server has in the place of what is only of here.</summary>
    public string ForElsewhere(string settings)
    {
        if (JsonNode.Parse(settings) is not JsonObject all) return settings;
        var usual = new ServerConfig();
        foreach (string name in Fixed.Keys.Concat(AsItStarted).Where(n => n != nameof(ServerConfig.ServerId)))
            if (all.FirstOrDefault(s => s.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Key is { } key) all[key] = JsonSerializer.SerializeToNode(name == nameof(ServerConfig.AdminApiKey) ? "" : ServerConfigCheck.Settings[name].GetValue(usual));
        return all.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>A notice goes to Discord and to nowhere else: any other address would be this computer asking in the name of the owner.</summary>
    public static bool IsDiscord(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? to) && to.Scheme == Uri.UriSchemeHttps && to.IsDefaultPort && to.UserInfo.Length == 0
        && (to.Host is "discord.com" or "discordapp.com" or "ptb.discord.com" or "canary.discord.com") && to.AbsolutePath.StartsWith("/api/", StringComparison.Ordinal);

    /// <summary>
    /// The owner bans by address and their scripts tell one address from another, and nobody learns where a player lives: it is always the same made-up one
    /// for the same house, from a range that nobody uses. This computer is still itself.
    /// </summary>
    public IPAddress Veil(IPAddress real)
    {
        if (real.IsIPv4MappedToIPv6) real = real.MapToIPv4();
        if (IPAddress.IsLoopback(real)) return real;
        ReadOnlySpan<byte> house = real.GetAddressBytes() is { Length: 16 } six ? six.AsSpan(0, 8) : real.GetAddressBytes();
        byte[] hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(VeilKey), house);
        return new IPAddress([(byte)(240 | hash[0] & 15), hash[1], hash[2], (byte)Math.Clamp((int)hash[3], 1, 254)]);
    }

    /// <summary>Why that order of the console is not for a hosted server. Null when it is.</summary>
    public static string? Refuses(string order) => NotHere.Contains(order, StringComparer.OrdinalIgnoreCase) ? I18n.F("str.hosted.order_fmt", "/" + order.ToLowerInvariant()) : null;

    /// <summary>A path that an order gives, only if it is inside the folder of the server.</summary>
    public static string? Inside(string folder, string path)
    {
        try
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(root, path.Trim().Trim('"')));
            return full.StartsWith(root, StringComparison.Ordinal) ? full : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }
}
