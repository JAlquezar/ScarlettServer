using System.Collections.Specialized;
using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

/// <summary>More than what somebody may send here.</summary>
internal sealed class TooBigException() : IOException("Too big");

/// <summary>A question to the administration, already with its key checked.</summary>
internal sealed record AdminAsk(string Method, string Path, string Body, NameValueCollection Query)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    public bool Gets(string path) => Method == "GET" && Path == path;
    public bool Posts(string path) => Method == "POST" && Path == path;
    public string Text(string name) => Query[name]?.Trim() ?? "";
    public int Number(string name, int usual, int least, int most) => int.TryParse(Query[name], out int n) ? Math.Clamp(n, least, most) : usual;

    /// <summary>What was sent. Nothing, or something that is not what was asked for, is a 400.</summary>
    public T Read<T>() where T : class => (Body.Length == 0 ? null : JsonSerializer.Deserialize<T>(Body, Options)) ?? throw new JsonException("Empty");
}

/// <summary>What the administration answers.</summary>
internal sealed record AdminReply(int Code, object Body)
{
    public static AdminReply Ok(object body) => new(200, body);
    public static AdminReply Done { get; } = new(200, new { ok = true });
    public static AdminReply Wrong(string message) => new(400, new { ok = false, message });
    public static AdminReply Missing(string message) => new(404, new { ok = false, message });
    public static AdminReply Conflict(string message) => new(409, new { ok = false, message });
    public static AdminReply Needs(string what) => Wrong(I18n.F("str.api.needs_fmt", what));
}
