using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed record BackendPortProbeResult(
    bool Ok,
    bool HttpReachable,
    long LatencyMs,
    string TestedHost,
    int InfoPort,
    int RelayPort,
    string ServerName,
    string Message,
    bool? UdpReachable = null,
    string? SeenAs = null,
    string? Note = null);

/// <summary>A server asks the hub to try its ports. Signed, because the hub only tries the UDP of whoever proves which server it is.</summary>
public sealed record PortCheckAsk(string Host, int InfoPort, int RelayPort, string Id = "", string UdpProbeKeyHex = "", string PublicKeyHex = "", long TimestampUtc = 0, string SignatureHex = "");

/// <summary>
/// Auto-discovers the central ScarlettBackend Hub (configured URL, local backend.json, or GitHub fallback),
/// verifies external port reachability via /api/v1/tools/check-ports, and imports curated Mods from /api/catalog/mods.
/// </summary>
public static class MasterBackendClient
{
    public const string DiscoveryCatalogUrl =
        "https://raw.githubusercontent.com/JAlquezar/ScarlettLauncher/main/catalog/backend.json";
    public const string DefaultMasterBackendUrl = "https://scarlett-api.jalquezar.com";

    private static readonly HttpClient Http = new(Ipv4First.Handler()) { Timeout = TimeSpan.FromSeconds(4.5) };
    /// <summary>Trying the ports takes the hub some seconds.</summary>
    private static readonly HttpClient CheckHttp = new(Ipv4First.Handler()) { Timeout = TimeSpan.FromSeconds(12) };
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static string _cachedDiscoveredUrl = "";
    private static DateTimeOffset _cachedAtUtc = DateTimeOffset.MinValue;

    public static async Task<string> ResolveEffectiveBackendUrlAsync(string? configuredUrl, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(configuredUrl))
            return configuredUrl.Trim().TrimEnd('/');

        if (!string.IsNullOrWhiteSpace(_cachedDiscoveredUrl)
            && (DateTimeOffset.UtcNow - _cachedAtUtc).TotalMinutes < 10)
        {
            return _cachedDiscoveredUrl;
        }

        string localFile = Path.Combine(AppContext.BaseDirectory, "backend.json");
        if (File.Exists(localFile))
        {
            try
            {
                string found = ExtractMasterUrl(await File.ReadAllTextAsync(localFile, ct));
                if (!string.IsNullOrEmpty(found))
                {
                    _cachedDiscoveredUrl = found;
                    _cachedAtUtc = DateTimeOffset.UtcNow;
                    return found;
                }
            }
            catch { /* fallback to remote discovery */ }
        }

        try
        {
            using var res = await Http.GetAsync(DiscoveryCatalogUrl, ct);
            if (res.IsSuccessStatusCode)
            {
                string found = ExtractMasterUrl(await res.Content.ReadAsStringAsync(ct));
                _cachedDiscoveredUrl = found;
                _cachedAtUtc = DateTimeOffset.UtcNow;
                return found;
            }
        }
        catch { /* offline or not configured */ }

        return DefaultMasterBackendUrl;
    }

    public static async Task<BackendPortProbeResult> CheckPortsViaBackendAsync(string backendUrl, PortCheckAsk ask, CancellationToken ct)
    {
        string baseUrl = (backendUrl ?? "").Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return new BackendPortProbeResult(false, false, 0, ask.Host, ask.InfoPort, ask.RelayPort, "",
                "No Master Backend URL configured.");
        }

        using var res = await CheckHttp.PostAsJsonAsync($"{baseUrl}/api/v1/tools/check-ports", ask, ct);
        string body = await res.Content.ReadAsStringAsync(ct);
        res.EnsureSuccessStatusCode();
        BackendPortProbeResult? parsed = JsonSerializer.Deserialize<BackendPortProbeResult>(body, JsonOptions);
        return parsed ?? new BackendPortProbeResult(false, false, 0, ask.Host, ask.InfoPort, ask.RelayPort, "", $"HTTP {(int)res.StatusCode}");
    }

    public static async Task<IReadOnlyList<ServerModEntry>> FetchBackendModsCatalogAsync(string backendUrl, CancellationToken ct)
    {
        string baseUrl = (backendUrl ?? "").Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl))
            return [];

        using var res = await Http.GetAsync($"{baseUrl}/api/catalog/mods", ct);
        res.EnsureSuccessStatusCode();
        using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        if (!doc.RootElement.TryGetProperty("mods", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<ServerModEntry>();
        foreach (JsonElement el in arr.EnumerateArray())
        {
            string id = el.TryGetProperty("id", out var pId) ? (pId.GetString() ?? "") : "";
            string name = el.TryGetProperty("name", out var pName) ? (pName.GetString() ?? id) : id;
            string ver = el.TryGetProperty("version", out var pVer) ? (pVer.GetString() ?? "1.0.0") : "1.0.0";
            string dl = el.TryGetProperty("downloadUrl", out var pDl) ? (pDl.GetString() ?? "") : "";
            string sha = el.TryGetProperty("sha256", out var pSha) ? (pSha.GetString() ?? "") : "";
            string owner = el.TryGetProperty("repoOwner", out var pOwn) ? (pOwn.GetString() ?? "") : "";
            string repo = el.TryGetProperty("repoName", out var pRep) ? (pRep.GetString() ?? "") : "";

            if (string.IsNullOrWhiteSpace(dl) && !string.IsNullOrWhiteSpace(owner) && !string.IsNullOrWhiteSpace(repo))
                dl = $"https://github.com/{owner}/{repo}/releases/latest";

            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(dl))
            {
                list.Add(new ServerModEntry
                {
                    Id = id,
                    Name = name,
                    Version = string.IsNullOrWhiteSpace(ver) ? "1.0.0" : ver,
                    DownloadUrl = dl,
                    Sha256 = sha,
                    Required = true,
                });
            }
        }
        return list;
    }

    private static string ExtractMasterUrl(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("masterBackendUrl", out JsonElement el)
            ? (el.GetString() ?? "").Trim().TrimEnd('/')
            : "";
    }
}
