using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.Database;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

internal sealed record AdminAceInput(string? Action, string? Principal, string? Object, bool Allow = true, string? Parent = null);
internal sealed record TriggerEventJsonInput(string? SessionToken, string? EventName, object?[]? Args);

public sealed partial class ServerApiHost
{
    public AcePermissionService Ace { get; private set; } = default!;
    public EventRateLimiter EventLimiter { get; } = new();
    public ScriptHostManager Scripts { get; private set; } = default!;
    public ResourceWatcherService Watcher { get; private set; } = default!;

    private void InitResourcesV2(string dataDir)
    {
        Ace = new AcePermissionService(Path.Combine(dataDir, "ace.json"));
        Scripts = new ScriptHostManager(Ace, StateBags, Kvp, EmitLog, BroadcastScriptNetEvent);
        Watcher = new ResourceWatcherService(Resources.DirectoryPath, OnResourceFolderChanged);
        InitDatabase(dataDir);
    }

    private void StartResourcesV2()
    {
        ApplyStaticServerCfgIfPresent();
        LoadPvpRule();
        lock (_engineGate)
        {
            _resourcesOpen = true;
            if (!_config.ClientScripts || !ResourceVm.Available(out _)) StartOldEngine();
            ApplyScripts();
        }
        Watcher.Start();
    }

    private void StopResourcesV2()
    {
        Watcher.Stop();
        _resourcesOpen = false;
        ApplyScripts();
        Scripts.StopLoop();
        foreach (ResourceInfo r in Resources.GetAll())
            Scripts.StopResource(r.Id);
        Database.Close();
    }

    private void ApplyStaticServerCfgIfPresent()
    {
        string cfgFile = Path.Combine(BaseDirectory, "server.cfg");
        if (!File.Exists(cfgFile)) return;
        try
        {
            ParsedServerCfg parsed = ServerCfgParser.Parse(File.ReadAllText(cfgFile), name => ManifestParser.SafePath(BaseDirectory, name) is { } other ? File.ReadAllText(other) : null);
            foreach (string problem in parsed.Problems) EmitLog("WARN", "resources", $"server.cfg: {problem}");
            foreach (AceRule r in parsed.AceRules) Ace.AddAce(r.Principal, r.AceObject, r.Allow, persist: false);
            foreach (PrincipalLink l in parsed.PrincipalLinks) Ace.AddPrincipal(l.Child, l.Parent, persist: false);
            _cfgOrder.Clear();
            foreach ((string name, bool run) in parsed.EnsureResources.Select(r => (r, true)).Concat(parsed.StopResources.Select(r => (r, false))))
            {
                IReadOnlyList<string> found = Resources.Named(name);
                foreach (string id in found)
                {
                    if (run) _cfgOrder.Add(id);
                    if (!run || !Resources.StaysStopped(id)) Resources.SetRunning(id, run);
                    else EmitLog("INFO", "resources", $"server.cfg starts '{id}', but you stopped it: it stays stopped until you start it in the panel or with /resource start {id}");
                }
                if (found.Count == 0) EmitLog("WARN", "resources", $"server.cfg: there is no resource '{name}'");
            }
            foreach (var kv in parsed.Convars)
            {
                if (!kv.Key.Equals(DatabaseService.AddressSetting, StringComparison.OrdinalIgnoreCase)) Kvp.SetString("server.cfg", kv.Key, kv.Value);
                bool replicated = parsed.Replicated.Contains(kv.Key);
                if (replicated && kv.Key.Equals(DatabaseService.AddressSetting, StringComparison.OrdinalIgnoreCase))
                {
                    replicated = false;  // it has a password inside
                    EmitLog("WARN", "resources", $"server.cfg: {kv.Key} is written with setr, that sends it to every player. It was kept here: write it with set.");
                }
                _serverConvars[kv.Key] = (kv.Value, replicated);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException) { EmitLog("ERROR", "resources", $"server.cfg: {ex.Message}"); }
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Value, bool Replicated)> _serverConvars = new(StringComparer.OrdinalIgnoreCase);

    private void OnResourceFolderChanged(string folderName)
    {
        Resources.ScanAndReload();
        CoreEconomy.ReloadFromResources(Resources);
        string resDir = Path.Combine(Resources.DirectoryPath, folderName);
        if (ManifestParser.LoadFromFolder(resDir) is { } m && Resources.IsRunning(m.Id))
            StartResource(m, resDir);
        EmitLog("INFO", "resources", $"Hot-reloaded resource folder '{folderName}'.");
    }

    private void BroadcastScriptNetEvent(string eventName, string target, byte[] msgpackArgs)
    {
        string payload = $"SEVENT:{eventName}|{target}|{Convert.ToBase64String(msgpackArgs)}";
        if (payload.Length <= 1400)
            UdpRelay?.BroadcastRaw(payload);
    }

    private async Task<bool> HandleResourceV2PublicRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        if (method == "GET" && path == "/api/resources/manifest")
        {
            var active = new List<object>();
            foreach (ResourceInfo info in Resources.GetAll().Where(r => r.Running && r.ClientDistribute))
            {
                ParsedResourceManifest? pm = Resources.GetParsedManifest(info.Id);
                if (pm is null) continue;
                var assets = new List<object>();
                foreach (string rel in pm.SharedScripts.Concat(pm.ClientScripts).Concat(pm.Files).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string? fp = Resources.ResolveDownloadPath(info.Id, rel);
                    if (fp is null) continue;
                    long len = new FileInfo(fp).Length;
                    string sha = ComputeFileSha256(fp);
                    string kind = pm.SharedScripts.Contains(rel, StringComparer.OrdinalIgnoreCase) ? "shared"
                        : (pm.ClientScripts.Contains(rel, StringComparer.OrdinalIgnoreCase) ? "client" : "file");
                    assets.Add(new { path = rel, kind, sha256 = sha, sizeBytes = len });
                }
                foreach (StreamAssetEntry sa in pm.StreamAssets)
                    assets.Add(new { path = sa.RelativePath, kind = "stream", sha256 = sa.Sha256, sizeBytes = sa.SizeBytes });

                active.Add(new { id = pm.Id, name = pm.Name, version = pm.Version, uiPage = pm.UiPage, exports = pm.Exports, assets });
            }
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, resources = active });
            return true;
        }

        if (method == "GET" && path.StartsWith("/api/resources/file/", StringComparison.Ordinal))
        {
            string rest = path["/api/resources/file/".Length..];
            int slash = rest.IndexOf('/');
            if (slash <= 0 || slash >= rest.Length - 1)
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Expected /api/resources/file/{id}/{path}" });
                return true;
            }
            string id = Uri.UnescapeDataString(rest[..slash]);
            string relPath = Uri.UnescapeDataString(rest[(slash + 1)..]);
            string? full = Resources.ResolveDownloadPath(id, relPath);
            if (full is null)
            {
                await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Resource file not found." });
                return true;
            }
            string sha = ComputeFileSha256(full);
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/octet-stream";
            ctx.Response.Headers["X-Sha256"] = sha;
            ctx.Response.Headers["ETag"] = $"\"{sha}\"";
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            await using FileStream fs = File.OpenRead(full);
            ctx.Response.ContentLength64 = fs.Length;
            await fs.CopyToAsync(ctx.Response.OutputStream);
            ctx.Response.Close();
            return true;
        }

        if (method == "GET" && path.StartsWith("/api/resources/blob/", StringComparison.Ordinal))
        {
            await SendBlobAsync(ctx, path["/api/resources/blob/".Length..]);
            return true;
        }

        if (method == "POST" && path == "/api/events/trigger")
        {
            await HandleClientEventTriggerAsync(ctx);
            return true;
        }

        return false;
    }

    private async Task HandleClientEventTriggerAsync(HttpListenerContext ctx)
    {
        const int maxBodyBytes = 65536;
        using var ms = new MemoryStream();
        byte[] chunk = new byte[4096];
        int read;
        while ((read = await ctx.Request.InputStream.ReadAsync(chunk)) > 0)
        {
            if (ms.Length + read > maxBodyBytes)
            {
                await WriteJsonAsync(ctx.Response, 413, new { ok = false, code = "payload_too_large" });
                return;
            }
            ms.Write(chunk, 0, read);
        }
        byte[] raw = ms.ToArray();

        string? tokenFromBody = null;
        string? evName = ctx.Request.QueryString["event"];
        byte[] mpPayload;
        if ((ctx.Request.ContentType ?? "").Contains("msgpack", StringComparison.OrdinalIgnoreCase))
        {
            mpPayload = raw;
        }
        else
        {
            TriggerEventJsonInput? json = raw.Length > 0
                ? JsonSerializer.Deserialize<TriggerEventJsonInput>(Encoding.UTF8.GetString(raw), JsonOptions)
                : null;
            tokenFromBody = json?.SessionToken;
            evName ??= json?.EventName;
            mpPayload = MessagePackCodec.Encode(json?.Args ?? Array.Empty<object?>());
        }

        if (!TryResolveSession(tokenFromBody, ctx, out ActiveSession session))
        {
            await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Invalid session token." });
            return;
        }

        if (string.IsNullOrWhiteSpace(evName))
        {
            await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing eventName." });
            return;
        }

        if (_world is { } world)
        {
            if (!world.Knows(session.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 409, new { ok = false, message = "The player is not in the game yet." });
                return;
            }
            world.MessageArrived(session.PlayerId, new Net.ScriptMessage(Net.ScriptMessageKind.ClientEvent, evName.Trim()) { Data = mpPayload });
            await WriteJsonAsync(ctx.Response, 200, new { ok = true });
            return;
        }

        EventRateDecision decision = EventLimiter.TryConsume(session.PlayerId, evName, mpPayload.Length, Environment.TickCount64);
        if (!decision.Allowed)
        {
            await WriteJsonAsync(ctx.Response, 429, new { ok = false, code = decision.Reason, retryAfterMs = decision.RetryAfterMs });
            return;
        }

        Scripts.DispatchEvent(evName.Trim(), session.PlayerId, mpPayload);
        await WriteJsonAsync(ctx.Response, 200, new { ok = true });
    }

    private async Task<bool> HandleAdminResourceV2Async(HttpListenerContext ctx, string method, string path, string body)
    {
        if (method == "GET" && path == "/api/admin/resources/validate")
        {
            ResourceValidationReport rep = ResourceConflictDetector.ValidateDirectory(Resources.DirectoryPath);
            await WriteJsonAsync(ctx.Response, 200, new { ok = rep.Ok, resourceCount = rep.ResourceCount, issues = rep.Issues });
            return true;
        }

        if (method == "GET" && path == "/api/admin/scripts/stats")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                available = Scripts.IsRuntimeAvailable,
                version = Scripts.RuntimeVersion,
                rateLimiterAllowed = EventLimiter.TotalAllowed,
                rateLimiterRejected = EventLimiter.TotalRejected,
                vms = _world is { } world ? await world.Ask(world.Snapshot) : Scripts.GetStatsSnapshot(),
            });
            return true;
        }

        if (path == "/api/admin/ace")
        {
            if (method == "GET")
            {
                var snap = Ace.GetSnapshot();
                await WriteJsonAsync(ctx.Response, 200, new { ok = true, rules = snap.Rules, principals = snap.Principals });
                return true;
            }
            AdminAceInput? req = JsonSerializer.Deserialize<AdminAceInput>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.Principal))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing principal." });
                return true;
            }
            string act = (req.Action ?? "add_ace").Trim().ToLowerInvariant();
            if (act == "add_principal" && !string.IsNullOrWhiteSpace(req.Parent)) Ace.AddPrincipal(req.Principal, req.Parent);
            else if (act == "remove_principal" && !string.IsNullOrWhiteSpace(req.Parent)) Ace.RemovePrincipal(req.Principal, req.Parent);
            else if (act == "remove_ace" && !string.IsNullOrWhiteSpace(req.Object)) Ace.RemoveAce(req.Principal, req.Object);
            else if (!string.IsNullOrWhiteSpace(req.Object)) Ace.AddAce(req.Principal, req.Object, req.Allow);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true });
            return true;
        }

        return false;
    }

    private static string ComputeFileSha256(string path)
    {
        using FileStream fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }
}
