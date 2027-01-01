using System.IO;
using System.Net;

namespace ScarlettServer.Services;

public sealed partial class ServerApiHost
{
    private async Task<bool> HandleSaveTemplateRoutesAsync(HttpListenerContext ctx, string method, string path)
    {
        if (method != "GET" || !string.Equals(path, "/api/save-template", StringComparison.OrdinalIgnoreCase))
            return false;

        if (!SaveTemplate.TryGetTemplatePath(out string zipPath, out SaveTemplateInfo info))
        {
            await WriteJsonAsync(ctx.Response, 404, new { ok = false, message = "No online save template configured on this server." });
            return true;
        }

        await SendFileAsync(ctx, zipPath, "application/zip", info.FileName);
        return true;
    }
}
