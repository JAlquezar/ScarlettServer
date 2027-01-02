using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

internal sealed record WhitelistSubmitInput(string? PlayerId, string? PlayerName, string? Note, string? PublicKeyHex);
internal sealed record WhitelistResolveInput(string? Id, bool Approve, string? Actor, string? Reason);

public sealed partial class ServerApiHost
{
    public WhitelistRequestService WhitelistRequests { get; private set; } = default!;

    private void InitWhitelistRequests(string dataDir)
    {
        WhitelistRequests = new WhitelistRequestService(Path.Combine(dataDir, "whitelist_requests.json"));
    }

    private async Task<bool> HandleWhitelistPublicRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        if (method == "GET" && path == "/api/whitelist/status")
        {
            string playerId = (ctx.Request.QueryString["playerId"] ?? "").Trim();
            if (string.IsNullOrEmpty(playerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing playerId." });
                return true;
            }
            bool whitelisted = Access.IsWhitelisted(playerId);
            WhitelistRequestRecord? latest = WhitelistRequests.GetLatestForPlayer(playerId);
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                playerId,
                whitelistEnabled = _config.EnableWhitelist,
                whitelisted,
                status = whitelisted ? "approved" : (latest?.Status ?? "none"),
                // Anybody may ask with the id of another one: what they wrote is for the staff.
                request = latest is null ? null : new { latest.Id, latest.PlayerId, latest.PlayerName, latest.Status, latest.ReviewReason },
            });
            return true;
        }

        if (method == "POST" && path == "/api/whitelist/request")
        {
            WhitelistSubmitInput? req = JsonSerializer.Deserialize<WhitelistSubmitInput>(await BodyOf(ctx), JsonOptions);
            string pid = (req?.PlayerId ?? "").Trim();
            if (string.IsNullOrEmpty(pid))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing playerId." });
                return true;
            }
            if (Access.IsWhitelisted(pid))
            {
                await WriteJsonAsync(ctx.Response, 200, new { ok = true, whitelisted = true, status = "approved", message = "Already whitelisted." });
                return true;
            }
            WhitelistRequestRecord rec = WhitelistRequests.SubmitRequest(pid, req?.PlayerName ?? pid, req?.Note, req?.PublicKeyHex);
            Logs.WriteAudit("WhitelistRequest", "submit", pid, rec.Id);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, whitelisted = false, status = rec.Status, request = rec });
            return true;
        }

        return false;
    }

    private async Task<bool> HandleAdminWhitelistRequestsAsync(HttpListenerContext ctx, string method, string path, string body)
    {
        if (method == "GET" && path == "/api/admin/whitelist/requests")
        {
            string? status = ctx.Request.QueryString["status"];
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                requests = WhitelistRequests.GetAll(status),
            });
            return true;
        }

        if (method == "POST" && path == "/api/admin/whitelist/requests/resolve")
        {
            WhitelistResolveInput? req = JsonSerializer.Deserialize<WhitelistResolveInput>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.Id))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing request id." });
                return true;
            }
            WhitelistRequestRecord? resolved = WhitelistRequests.Resolve(req.Id, req.Approve, req.Actor ?? _remoteActor.Value ?? "Admin", req.Reason);
            if (resolved is null)
            {
                await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Whitelist request not found." });
                return true;
            }
            if (req.Approve)
            {
                Access.AddToWhitelist(resolved.PlayerId, $"In-Launcher request {resolved.Id}: {resolved.Note}");
                EmitLog("INFO", "whitelist", $"Approved In-Launcher whitelist request {resolved.Id} for {resolved.PlayerName} ({resolved.PlayerId}).");
            }
            Logs.WriteAudit(resolved.ReviewedBy, req.Approve ? "whitelist_approve" : "whitelist_reject", resolved.PlayerId, resolved.Id);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, request = resolved });
            return true;
        }

        return false;
    }
}
