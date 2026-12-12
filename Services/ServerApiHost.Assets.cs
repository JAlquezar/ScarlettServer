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

        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = "application/zip";
        ctx.Response.Headers["X-Sha256"] = info.Sha256;
        ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
        if (!string.IsNullOrWhiteSpace(info.FileName))
            ctx.Response.Headers["Content-Disposition"] = $"attachment; filename=\"{info.FileName}\"";

        await using FileStream fs = new(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        ctx.Response.ContentLength64 = fs.Length;
        await fs.CopyToAsync(ctx.Response.OutputStream);
        ctx.Response.OutputStream.Close();
        return true;
    }
}
