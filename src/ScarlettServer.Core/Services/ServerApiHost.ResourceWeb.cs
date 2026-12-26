using System.IO;
using System.Net;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>http://server:port/resource/... goes to the resource with that name, if it called SetHttpHandler.</summary>
public sealed partial class ServerApiHost
{
    private const int MaxQuestionBytes = 4 << 20;
    /// <summary>The server writes them, or they would change how the connection is read.</summary>
    private static readonly HashSet<string> OwnHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Content-Length", "Transfer-Encoding", "Connection", "Keep-Alive", "Content-Security-Policy", "X-Content-Type-Options", "Service-Worker-Allowed", "Set-Cookie",
    };

    private async Task<bool> TryResourceWebAsync(HttpListenerContext ctx, string method)
    {
        if (_world is not { } world || ctx.Request.RawUrl is not { } raw) return false;
        string[] parts = raw.TrimStart('/').Split('/', 2);
        int query = parts[0].IndexOf('?');
        string resource = Uri.UnescapeDataString(query < 0 ? parts[0] : parts[0][..query]);
        string path = "/" + (parts.Length > 1 ? parts[1] : "") + (query < 0 ? "" : parts[0][query..]);
        if (resource.Length is 0 or > 64 || resource.Equals("api", StringComparison.OrdinalIgnoreCase)) return false;

        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        byte[]? body = ctx.Request.HasEntityBody ? await ScriptWorld.ReadUpToAsync(ctx.Request.InputStream, MaxQuestionBytes, limit.Token) : [];
        if (body is null)
        {
            await WriteJsonAsync(ctx.Response, 413, new { ok = false, message = "Too big" });
            return true;
        }
        var headers = ctx.Request.Headers.AllKeys.OfType<string>().Select(name => (name, ctx.Request.Headers[name] ?? "")).ToList();
        WebAnswer? answer = await world.AskResourceAsync(resource, new WebQuestion(ctx.Request.RemoteEndPoint.ToString(), method, path, headers, body));
        if (answer is null) return false;

        HttpListenerResponse r = ctx.Response;
        r.StatusCode = answer.Status;
        foreach ((string name, string value) in answer.Headers)
        {
            if (OwnHeaders.Contains(name)) continue;
            if (name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) r.ContentType = value;
            else r.Headers[name] = value;
        }
        // The panel of the server lives at the same address: what a resource shows must not be able to read it.
        r.Headers["Content-Security-Policy"] = "sandbox allow-scripts allow-forms allow-popups allow-downloads";
        r.Headers["X-Content-Type-Options"] = "nosniff";
        r.ContentLength64 = answer.Body.Length;
        await r.OutputStream.WriteAsync(answer.Body);
        r.Close();
        return true;
    }
}
