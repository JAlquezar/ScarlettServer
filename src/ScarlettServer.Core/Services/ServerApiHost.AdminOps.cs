using System.Globalization;
using System.IO;
using System.Net;
using System.Text.Json;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

internal sealed record AdminPresetRequest(string? Preset);
internal sealed record AdminRconRequest(string? Command);
internal sealed record AdminResourceStateRequest(string? Id, bool Running);
internal sealed record AdminWarnRequest(string? PlayerId, string? Reason);
internal sealed record AdminStaffShiftRequest(string? Action, string? PlayerId, string? Role, int DurationMinutes = 120);
internal sealed record AdminApprovalInput(
    string? Action,
    string? RequestId,
    string? TargetAction,
    string? Target,
    string? Reason,
    string? RequestedBy,
    string? ReviewerId,
    string? Note,
    bool Approve = true);
internal sealed record AdminStateBagRequest(string? BagName, string? Key, string? ValueJson, bool Replicated = true);

public sealed partial class ServerApiHost
{
    private async Task<bool> HandleAdminPlatformOpsAsync(HttpListenerContext ctx, string method, string path, string body)
    {
        if (method == "GET" && path == "/api/admin/presets")
        {
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, presets = WorldPresetService.Presets });
            return true;
        }

        if (method == "POST" && path == "/api/admin/preset")
        {
            AdminPresetRequest? req = JsonSerializer.Deserialize<AdminPresetRequest>(body, JsonOptions);
            if (!WorldPresetService.TryApply(req?.Preset, _config, WorldSync, ConfigFilePath, out WorldPresetInfo? preset) || preset is null)
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Unknown world preset." });
                return true;
            }
            UdpRelay?.BroadcastRaw($"WORLD:{WorldSync.SerializeCompactState()}");
            Logs.WriteAudit("RemoteAPI", "apply_preset", preset.Id, preset.Name);
            EmitLog("INFO", "world", $"World preset applied: {preset.Name} ({preset.Id})");
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, preset, world = WorldSync.GetSnapshot() });
            return true;
        }

        if (method == "POST" && path == "/api/admin/rcon")
        {
            AdminRconRequest? req = JsonSerializer.Deserialize<AdminRconRequest>(body, JsonOptions);
            RconExecutionResult res = Rcon.ExecuteCommand(req?.Command ?? "", this, _config, ConfigFilePath, "WebAdminRCON");
            await WriteJsonAsync(ctx.Response, 200, new { ok = res.Ok, command = res.Command, output = res.OutputLines });
            return true;
        }

        if (method == "POST" && path == "/api/admin/resources/state")
        {
            AdminResourceStateRequest? req = JsonSerializer.Deserialize<AdminResourceStateRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.Id) || !Resources.SetRunning(req.Id.Trim(), req.Running))
            {
                await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "Resource not found." });
                return true;
            }
            if (req.Running && req.Id.Equals(ScarlettCoreEconomyService.ResourceId, StringComparison.OrdinalIgnoreCase))
                CoreEconomy.ReloadFromResources(Resources);
            if (req.Running && Scripts.IsRuntimeAvailable)
            {
                ParsedResourceManifest? pm = Resources.GetParsedManifest(req.Id.Trim());
                ResourceInfo? info = Resources.GetAll().FirstOrDefault(r => r.Id.Equals(req.Id.Trim(), StringComparison.OrdinalIgnoreCase));
                if (pm is not null && info is not null)
                    Scripts.StartResource(pm, Path.Combine(Resources.DirectoryPath, info.FolderName));
            }
            else if (!req.Running)
            {
                Scripts.StopResource(req.Id.Trim());
            }
            Logs.WriteAudit("RemoteAPI", req.Running ? "resource_start" : "resource_stop", req.Id.Trim());
            StateChanged?.Invoke();
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, id = req.Id.Trim(), running = req.Running });
            return true;
        }

        if (method == "POST" && path == "/api/admin/warn")
        {
            AdminWarnRequest? req = JsonSerializer.Deserialize<AdminWarnRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing playerId." });
                return true;
            }
            string reason = string.IsNullOrWhiteSpace(req.Reason) ? "Staff warning" : req.Reason.Trim();
            Commands.Enqueue(req.PlayerId.Trim(), "announce", new Dictionary<string, string> { ["text"] = $"[WARN] {reason}" });
            Logs.WriteAudit("RemoteAPI", "warn", req.PlayerId.Trim(), reason);
            Webhooks.Enqueue(_config, "admin", "Player Warned", $"`{req.PlayerId.Trim()}` warned: {reason}", 0xE6A23C);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true });
            return true;
        }

        if (path == "/api/admin/staff/shifts")
        {
            if (method == "GET")
            {
                await WriteJsonAsync(ctx.Response, 200, new { ok = true, shifts = Staff.GetActiveShifts() });
                return true;
            }
            AdminStaffShiftRequest? req = JsonSerializer.Deserialize<AdminStaffShiftRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.PlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing playerId." });
                return true;
            }
            if (string.Equals(req.Action, "end", StringComparison.OrdinalIgnoreCase))
            {
                bool ended = Staff.EndShift(req.PlayerId);
                await WriteJsonAsync(ctx.Response, 200, new { ok = ended });
                return true;
            }
            StaffShiftEntry sh = Staff.StartShift(req.PlayerId, req.Role ?? "mod", req.DurationMinutes, "RemoteAPI");
            Logs.WriteAudit("RemoteAPI", "staff_shift_start", sh.PlayerId, $"{sh.Role} ({req.DurationMinutes}m)");
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, shift = sh });
            return true;
        }

        if (path == "/api/admin/staff/approvals")
        {
            if (method == "GET")
            {
                await WriteJsonAsync(ctx.Response, 200, new { ok = true, approvals = Staff.GetApprovals() });
                return true;
            }
            AdminApprovalInput? req = JsonSerializer.Deserialize<AdminApprovalInput>(body, JsonOptions);
            if (req is null)
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Invalid approval payload." });
                return true;
            }
            if (string.Equals(req.Action, "resolve", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(req.RequestId))
                {
                    await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing requestId." });
                    return true;
                }
                var resolved = Staff.ResolveApproval(req.RequestId, req.Approve, req.ReviewerId ?? "RemoteAPI", req.Note ?? "", enforceDistinctReviewer: true);
                if (!resolved.Ok)
                {
                    await WriteJsonAsync(ctx.Response, resolved.Code == "not_found" ? 404 : 409, new { ok = false, code = resolved.Code });
                    return true;
                }
                if (resolved.Request is { Status: "approved" } r && r.Action == "ban" && !string.IsNullOrWhiteSpace(r.Target))
                    BanPlayer(r.Target, null, null, r.Reason, null, false, $"Approved:{r.ReviewedBy}");
                await WriteJsonAsync(ctx.Response, 200, new { ok = true, approval = resolved.Request });
                return true;
            }

            if (string.IsNullOrWhiteSpace(req.TargetAction) || string.IsNullOrWhiteSpace(req.Target))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing targetAction or target." });
                return true;
            }
            StaffApprovalRequest created = Staff.CreateApproval(req.TargetAction, req.Target, req.Reason ?? "", req.RequestedBy ?? "staff");
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, approval = created });
            return true;
        }

        if (method == "POST" && path == "/api/admin/statebags")
        {
            AdminStateBagRequest? req = JsonSerializer.Deserialize<AdminStateBagRequest>(body, JsonOptions);
            if (req is null || string.IsNullOrWhiteSpace(req.Key))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing key." });
                return true;
            }
            var entry = StateBags.Set(req.BagName ?? "global", req.Key, req.ValueJson ?? "null", req.Replicated);
            await WriteJsonAsync(ctx.Response, 200, new { ok = true, entry });
            return true;
        }

        if (method == "GET" && path == "/api/admin/anticheat")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                enabled = AntiCheatOption.IsRecording(_config.AntiCheat),
                mode = _config.AntiCheat,
                checks = UdpRelay?.Recorder.Checks ?? 0,
                violations = UdpRelay?.Recorder.Total ?? 0,
                recent = UdpRelay?.Recorder.Recent().Select(r => new { r.Utc, r.PlayerId, Kind = r.Rule.ToString().ToLowerInvariant(), r.Value, r.Limit, r.Detail, r.Times }) ?? [],
            });
            return true;
        }

        if (method == "GET" && path == "/api/admin/webhooks")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                pending = Webhooks.PendingCount,
                delivered = Webhooks.DeliveredCount,
                failedAttempts = Webhooks.FailedAttemptCount,
                deadLetter = Webhooks.DeadLetterCount,
            });
            return true;
        }

        if (method == "GET" && path == "/api/admin/logs")
        {
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                storageBackend = Storage.BackendName,
                lines = Logs.GetRecentEntries(80).Select(l => l.Formatted).ToArray(),
            });
            return true;
        }

        if (await HandleAdminWhitelistRequestsAsync(ctx, method, path, body))
            return true;

        return await HandleAdminResourceV2Async(ctx, method, path, body);
    }
}
