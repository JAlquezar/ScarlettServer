using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services;

public enum UpdateCheckState { UpToDate, Available, Unreachable }

/// <summary><paramref name="Reason"/> says why nobody could answer. It is empty in the other two states.</summary>
public sealed record HostUpdateCheck(UpdateCheckState State, HostReleaseInfo? Release, string Reason);

public static partial class ServerUpdater
{
    /// <summary>
    /// Asks the API of GitHub, then its page and then the hub. Not being able to ask is a result, not an error:
    /// this only throws when <paramref name="ct"/> is cancelled.
    /// </summary>
    public static async Task<HostUpdateCheck> CheckAsync(string? hubUrl, CancellationToken ct, HttpClient? http = null)
    {
        http ??= ApiHttp;
        (HostReleaseInfo? release, string reason) = await AskAsync(() => FetchFromGitHubAsync(http, ct), ct);
        if (release is null)
            (release, _) = await AskAsync(() => FetchFromPageAsync(http, ct), ct);
        if (release is null)
        {
            string? hub = NormalizeHubUrl(string.IsNullOrWhiteSpace(hubUrl) ? DefaultMasterHubUrl : hubUrl);
            if (hub is not null)
                (release, _) = await AskAsync(() => FetchFromHubAsync(http, hub, ct), ct);
        }

        if (release is null)
            return new HostUpdateCheck(UpdateCheckState.Unreachable, null, reason);
        return new HostUpdateCheck(release.IsNewer ? UpdateCheckState.Available : UpdateCheckState.UpToDate, release, "");
    }

    public static string TimeoutReason => I18n.T("str.srv.update_why_timeout");

    private static async Task<(HostReleaseInfo? Release, string Reason)> AskAsync(Func<Task<HostReleaseInfo?>> ask, CancellationToken ct)
    {
        try
        {
            HostReleaseInfo? release = await ask();
            return (release, release is null ? I18n.T("str.srv.update_why_empty") : "");
        }
        catch (HttpRequestException ex)
        {
            return (null, ex.StatusCode is { } code ? I18n.F("str.srv.update_why_status_fmt", (int)code) : I18n.T("str.srv.update_why_offline"));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, TimeoutReason);
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException)
        {
            return (null, I18n.T("str.srv.update_why_empty"));
        }
    }

    private static async Task<HostReleaseInfo?> FetchFromGitHubAsync(HttpClient http, CancellationToken ct)
    {
        using HttpResponseMessage res = await http.GetAsync(
            $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest", ct);

        if (res.StatusCode == HttpStatusCode.NotFound)
            return null;
        res.EnsureSuccessStatusCode();

        using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        return await ReadReleaseAsync(http, doc.RootElement, "tag_name", "html_url", "browser_download_url", fromHub: false, ct);
    }

    /// <summary>
    /// The API answers 60 times an hour to everyone behind the same connection. The page of the last release
    /// has no such limit: its address says the version, and from it come the package and its checksum.
    /// </summary>
    private static async Task<HostReleaseInfo?> FetchFromPageAsync(HttpClient http, CancellationToken ct)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Head, $"{RepoUrl}/releases/latest");
        using HttpResponseMessage res = await http.SendAsync(ask, ct);
        if (!res.IsSuccessStatusCode)
            return null;

        string page = res.RequestMessage?.RequestUri?.AbsoluteUri ?? "";
        Match m = Regex.Match(page, @"/releases/tag/(v\d+\.\d+\.\d+)$");
        if (!m.Success)
            return null;

        string tag = m.Groups[1].Value;
        string zip = $"{RepoName}-{tag}-win-x64.zip";
        string files = $"{RepoUrl}/releases/download/{tag}";
        bool newer = IsNewerTag(CurrentTag, tag);
        string? sha = newer ? await FetchShaFromSumsAsync(http, $"{files}/SHA256SUMS.txt", zip, ct) : null;
        return new HostReleaseInfo(tag, zip, $"{files}/{zip}", sha, 0, page, newer);
    }

    private static async Task<HostReleaseInfo?> FetchFromHubAsync(HttpClient http, string cleanHub, CancellationToken ct)
    {
        using HttpResponseMessage res = await http.GetAsync(
            $"{cleanHub}/api/v1/releases/latest?repo={Uri.EscapeDataString(RepoName)}", ct);
        if (!res.IsSuccessStatusCode)
            return null;

        using JsonDocument doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        return await ReadReleaseAsync(http, doc.RootElement, "tag", "htmlUrl", "url", fromHub: true, ct);
    }

    private static async Task<HostReleaseInfo?> ReadReleaseAsync(
        HttpClient http, JsonElement root, string tagProp, string pageProp, string urlProp, bool fromHub, CancellationToken ct)
    {
        string tag = Text(root, tagProp);
        if (string.IsNullOrWhiteSpace(tag)
            || !root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        string? sumsUrl = null;
        var zips = new List<(string Name, string Url, long Size, string? Sha)>();
        foreach (JsonElement a in assets.EnumerateArray())
        {
            string name = Text(a, "name");
            string url = Text(a, urlProp);
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                continue;

            if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                sumsUrl = url;
            else if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                zips.Add((name, url, a.TryGetProperty("size", out JsonElement sz) && sz.TryGetInt64(out long s) ? s : 0, ShaOf(a)));
        }
        if (zips.Count == 0)
            return null;

        int pick = zips.FindIndex(z => z.Name.Contains("win-x64", StringComparison.OrdinalIgnoreCase));
        if (pick < 0) pick = zips.FindIndex(z => z.Name.Contains("ScarlettServer", StringComparison.OrdinalIgnoreCase));
        var zip = zips[Math.Max(pick, 0)];

        string? sha = zip.Sha;
        if (sha is null && sumsUrl is not null)
            sha = await FetchShaFromSumsAsync(http, sumsUrl, zip.Name, ct);

        string page = Text(root, pageProp);
        return new HostReleaseInfo(tag, zip.Name, zip.Url, sha, zip.Size,
            page.Length > 0 ? page : $"{RepoUrl}/releases/tag/{tag}", IsNewerTag(CurrentTag, tag), Text(root, "body"), fromHub);
    }

    private static string Text(JsonElement of, string property) =>
        of.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    /// <summary>GitHub writes it as "digest": "sha256:...", and the hub as "sha256".</summary>
    private static string? ShaOf(JsonElement asset)
    {
        string digest = Text(asset, "digest");
        string sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest["sha256:".Length..].Trim() : Text(asset, "sha256").Trim();
        return sha.Length == 64 ? sha : null;
    }

    private static async Task<string?> FetchShaFromSumsAsync(HttpClient http, string url, string assetName, CancellationToken ct)
    {
        string text;
        try { text = await http.GetStringAsync(url, ct); }
        catch (HttpRequestException) { return null; }  // without it the release is shown, but it is not installed

        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            Match m = Regex.Match(line, @"^([0-9a-fA-F]{64})\s+\*?(.+)$");
            if (m.Success && Path.GetFileName(m.Groups[2].Value.Trim()).Equals(assetName, StringComparison.OrdinalIgnoreCase))
                return m.Groups[1].Value;
        }
        return null;
    }

    private static string? NormalizeHubUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        string s = raw.Trim().TrimEnd('/');
        if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            s = "https://" + s;
        }
        return Uri.TryCreate(s, UriKind.Absolute, out Uri? u) ? u.ToString().TrimEnd('/') : null;
    }
}
