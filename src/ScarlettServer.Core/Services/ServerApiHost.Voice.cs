using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ScarlettServer.Services;

internal sealed record VoiceBlockInput(string? SessionToken, string? TargetPlayerId, bool Blocked = true);

public sealed partial class ServerApiHost
{
    public VoiceBlockStore VoiceBlocks { get; private set; } = default!;

    private void InitVoiceService(string dataDir)
    {
        VoiceBlocks = new VoiceBlockStore(Path.Combine(dataDir, "voice_blocks.json"));
    }

    private async Task<bool> HandleVoicePublicRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        if (method == "GET" && path == "/api/voice/blocks")
        {
            if (!TryResolveSession(null, ctx, out ActiveSession session))
            {
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Invalid session token." });
                return true;
            }
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                playerId = session.PlayerId,
                blocked = VoiceBlocks.GetBlockedBy(session.PlayerId),
            });
            return true;
        }

        if (method == "POST" && path == "/api/voice/block")
        {
            using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
            VoiceBlockInput? req = JsonSerializer.Deserialize<VoiceBlockInput>(await reader.ReadToEndAsync(), JsonOptions);
            if (!TryResolveSession(req?.SessionToken, ctx, out ActiveSession session))
            {
                await WriteJsonAsync(ctx.Response, 401, new { ok = false, message = "Invalid session token." });
                return true;
            }
            if (string.IsNullOrWhiteSpace(req?.TargetPlayerId))
            {
                await WriteJsonAsync(ctx.Response, 400, new { ok = false, message = "Missing targetPlayerId." });
                return true;
            }
            VoiceBlocks.SetBlocked(session.PlayerId, req.TargetPlayerId, req.Blocked);
            await WriteJsonAsync(ctx.Response, 200, new
            {
                ok = true,
                playerId = session.PlayerId,
                blocked = VoiceBlocks.GetBlockedBy(session.PlayerId),
            });
            return true;
        }

        return false;
    }
}
