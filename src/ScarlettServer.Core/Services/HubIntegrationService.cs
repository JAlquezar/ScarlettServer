using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

public sealed record GlobalBanCacheEntry(
    string PlayerId,
    string PublicKeyHex,
    string Reason,
    string AddedBy,
    DateTimeOffset? ExpiresUtc);

public sealed record SignedHeartbeatEnvelope(
    string Id,
    string Name,
    string Description,
    string Motd,
    string Region,
    string[] Tags,
    string Host,
    int RelayPort,
    int InfoPort,
    int PlayersOnline,
    int MaxPlayers,
    bool HasPassword,
    string Visibility,
    string GameVersion,
    long UptimeSeconds,
    string TransportMode,
    bool EnforceRequiredMods,
    int RequiredModsCount,
    ServerModEntry[] RequiredMods,
    int RegisteredPlayersCount,
    bool WhitelistEnabled,
    int QueueLength,
    string BannerUrl,
    string RulesText,
    string DiscordUrl,
    string WebsiteUrl,
    string PublicKeyHex,
    long HeartbeatTimestampUtc,
    string HeartbeatSignatureHex,
    string UdpProbeKeyHex = "",
    string ServerVersion = "",
    int ProtocolVersion = 0);

/// <summary>
/// Manages server Ed25519 identity for signed Hub heartbeats, opt-in Global Banlist caching, and Hub attestation verification.
/// </summary>
public sealed class HubIntegrationService
{
    private readonly object _banGate = new();
    private readonly byte[] _serverSeed32;
    private List<GlobalBanCacheEntry> _globalBans = new();

    public byte[] ServerPublicKey32 { get; }
    public string ServerPublicKeyHex { get; }
    public DateTimeOffset? LastBanlistSyncUtc { get; private set; }

    public HubIntegrationService(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        (_serverSeed32, ServerPublicKey32) = Snet2Ed25519.LoadOrCreateIdentity(Path.Combine(dataDir, "server_identity.json"));
        ServerPublicKeyHex = Convert.ToHexString(ServerPublicKey32).ToLowerInvariant();
    }

    public static byte[] BuildHeartbeatSigningMessage(
        string id,
        string name,
        string host,
        int infoPort,
        int relayPort,
        long timestampUtc) =>
        Encoding.UTF8.GetBytes($"hb-v1|{id}|{name}|{host}|{infoPort}|{relayPort}|{timestampUtc}");

    public SignedHeartbeatEnvelope BuildSignedHeartbeatPayload(ServerInfoPayload info, long? timestampOverride = null, string udpProbeKeyHex = "")
    {
        long ts = timestampOverride ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        byte[] msg = BuildHeartbeatSigningMessage(info.Id, info.Name, info.Host, info.InfoPort, info.RelayPort, ts);
        string sigHex = Convert.ToHexString(Snet2Ed25519.Sign(_serverSeed32, msg)).ToLowerInvariant();

        return new SignedHeartbeatEnvelope(
            info.Id,
            info.Name,
            info.Description,
            info.Motd,
            info.Region,
            info.Tags,
            info.Host,
            info.RelayPort,
            info.InfoPort,
            info.PlayersOnline,
            info.MaxPlayers,
            info.HasPassword,
            info.Visibility,
            info.GameVersion,
            info.UptimeSeconds,
            info.TransportMode,
            info.EnforceRequiredMods,
            info.RequiredModsCount,
            info.RequiredMods,
            info.RegisteredPlayersCount,
            info.WhitelistEnabled,
            info.QueueLength,
            info.BannerUrl,
            info.RulesText,
            info.DiscordUrl,
            info.WebsiteUrl,
            ServerPublicKeyHex,
            ts,
            sigHex,
            udpProbeKeyHex,
            info.ServerVersion,
            info.ProtocolVersion);
    }

    public PortCheckAsk BuildPortCheck(ServerConfig config, string udpProbeKeyHex, long? timestampOverride = null)
    {
        string host = config.PublicHost.Trim();
        long ts = timestampOverride ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        byte[] msg = Encoding.UTF8.GetBytes($"ports-v1|{config.ServerId}|{host}|{config.InfoPort}|{config.RelayPort}|{udpProbeKeyHex}|{ts}");
        return new(host, config.InfoPort, config.RelayPort, config.ServerId, udpProbeKeyHex, ServerPublicKeyHex, ts, Convert.ToHexString(Snet2Ed25519.Sign(_serverSeed32, msg)).ToLowerInvariant());
    }

    public async Task<bool> RefreshGlobalBanlistAsync(string hubBaseUrl, HttpClient http, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(hubBaseUrl)) return false;
        try
        {
            string url = hubBaseUrl.TrimEnd('/') + "/api/v1/banlist";
            using HttpResponseMessage res = await http.GetAsync(url, ct);
            if (!res.IsSuccessStatusCode) return false;

            using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            if (!doc.RootElement.TryGetProperty("bans", out JsonElement bansEl) || bansEl.ValueKind != JsonValueKind.Array)
                return false;

            var parsed = new List<GlobalBanCacheEntry>();
            foreach (JsonElement item in bansEl.EnumerateArray())
            {
                string pid = item.TryGetProperty("playerId", out var p) ? (p.GetString() ?? "") : "";
                string pub = item.TryGetProperty("publicKeyHex", out var k) ? (k.GetString() ?? "") : "";
                string reason = item.TryGetProperty("reason", out var r) ? (r.GetString() ?? "Global Hub Ban") : "Global Hub Ban";
                string addedBy = item.TryGetProperty("addedBy", out var a) ? (a.GetString() ?? "Hub") : "Hub";
                DateTimeOffset? exp = item.TryGetProperty("expiresUtc", out var ex) && ex.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(ex.GetString(), out DateTimeOffset parsedExp)
                    ? parsedExp
                    : null;
                parsed.Add(new GlobalBanCacheEntry(pid, pub, reason, addedBy, exp));
            }

            lock (_banGate)
            {
                _globalBans = parsed;
                LastBanlistSyncUtc = DateTimeOffset.UtcNow;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void SeedGlobalBansForTest(IEnumerable<GlobalBanCacheEntry> entries)
    {
        lock (_banGate)
        {
            _globalBans = entries.ToList();
            LastBanlistSyncUtc = DateTimeOffset.UtcNow;
        }
    }

    public GlobalBanCacheEntry? FindGlobalBan(string? playerId, string? publicKeyHex)
    {
        string pid = (playerId ?? "").Trim();
        string pub = (publicKeyHex ?? "").Trim();
        if (string.IsNullOrEmpty(pid) && string.IsNullOrEmpty(pub)) return null;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        lock (_banGate)
        {
            return _globalBans.FirstOrDefault(b =>
                (!b.ExpiresUtc.HasValue || b.ExpiresUtc.Value > now)
                && ((!string.IsNullOrEmpty(pid) && b.PlayerId.Equals(pid, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrEmpty(pub) && b.PublicKeyHex.Equals(pub, StringComparison.OrdinalIgnoreCase))));
        }
    }

    public static bool VerifyHubAttestation(
        string playerId,
        string playerName,
        string? publicKeyHex,
        long issuedUtc,
        string? attestationSignatureHex,
        string? hubPublicKeyHex)
    {
        if (string.IsNullOrWhiteSpace(playerId)
            || string.IsNullOrWhiteSpace(publicKeyHex)
            || string.IsNullOrWhiteSpace(attestationSignatureHex)
            || string.IsNullOrWhiteSpace(hubPublicKeyHex))
        {
            return false;
        }

        try
        {
            byte[] hubPub = Convert.FromHexString(hubPublicKeyHex.Trim());
            byte[] sig = Convert.FromHexString(attestationSignatureHex.Trim());
            string nick = string.IsNullOrWhiteSpace(playerName) ? playerId.Trim() : playerName.Trim();
            byte[] msg = Encoding.UTF8.GetBytes(
                $"attest-v1|{playerId.Trim()}|{nick}|{publicKeyHex.Trim().ToLowerInvariant()}|{issuedUtc}");
            return Snet2Ed25519.Verify(hubPub, msg, sig);
        }
        catch
        {
            return false;
        }
    }
}
