using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ScarlettServer.Services.Mcp;

public sealed record McpAnswer(string Text, bool Bad = false);

/// <param name="Schema">What it takes, as JSON Schema.</param>
/// <param name="Reads">It changes nothing.</param>
public sealed record McpTool(string Name, string Title, string Description, JsonObject Schema, bool Reads, Func<JsonObject, CancellationToken, Task<McpAnswer>> Run);

/// <summary>
/// The Model Context Protocol over the input and the output of the program: one message of JSON in each line. Both ways to begin are
/// understood: the one of 2026, where each request says its version, and the greeting of the versions before it.
/// </summary>
public sealed class McpServer(IReadOnlyList<McpTool> tools, string name, string version, string instructions)
{
    public const string Now = "2026-07-28";
    private const string VersionKey = "io.modelcontextprotocol/protocolVersion", AbilitiesKey = "io.modelcontextprotocol/clientCapabilities", ServerKey = "io.modelcontextprotocol/serverInfo";
    private const int BadJson = -32700, BadRequest = -32600, NoMethod = -32601, BadParams = -32602, BadVersion = -32022;
    /// <summary>The ones that begin with a greeting, the last one first.</summary>
    private static readonly string[] Before = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];

    private readonly ConcurrentDictionary<string, CancellationTokenSource> _running = new();
    private readonly SemaphoreSlim _writes = new(1, 1);
    private bool _greeted;

    /// <summary>Until the input ends, which is how the other side says goodbye.</summary>
    private static readonly TimeSpan LastAnswers = TimeSpan.FromSeconds(5);

    public async Task RunAsync(TextReader input, TextWriter output)
    {
        var all = new ConcurrentDictionary<Task, bool>();
        while (await input.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonNode? said;
            try { said = JsonNode.Parse(line); }
            catch (JsonException) { await SayAsync(output, Wrong(null, BadJson, "Parse error")).ConfigureAwait(false); continue; }

            Task<JsonNode?> answer = said is JsonArray many ? TakeAllAsync(many) : TakeAsync(said);
            Task task = WhenDoneAsync(answer, output);
            if (task.IsCompleted) continue;
            all[task] = true;
            _ = task.ContinueWith(t => all.TryRemove(t, out _), TaskScheduler.Default);
        }
        // Who wrote a last request and closed still reads its answer. What takes longer ends here.
        Task rest = Task.WhenAll(all.Keys);
        await Task.WhenAny(rest, Task.Delay(LastAnswers)).ConfigureAwait(false);
        foreach (CancellationTokenSource one in _running.Values) await one.CancelAsync().ConfigureAwait(false);
        await rest.ConfigureAwait(false);
    }

    private async Task WhenDoneAsync(Task<JsonNode?> answer, TextWriter output)
    {
        if (await answer.ConfigureAwait(false) is { } said) await SayAsync(output, said).ConfigureAwait(false);
    }

    private async Task SayAsync(TextWriter output, JsonNode said)
    {
        await _writes.WaitAsync().ConfigureAwait(false);
        try
        {
            await output.WriteAsync(said.ToJsonString() + "\n").ConfigureAwait(false);
            await output.FlushAsync().ConfigureAwait(false);
        }
        catch (IOException) { /* Nobody listens any more: the input ends too. */ }
        finally { _writes.Release(); }
    }

    /// <summary>Several together, which only some of the versions before have.</summary>
    private async Task<JsonNode?> TakeAllAsync(JsonArray many)
    {
        if (many.Count is 0 or > 64) return Wrong(null, BadRequest, "Invalid request");
        JsonNode?[] answers = await Task.WhenAll(many.Select(TakeAsync)).ConfigureAwait(false);
        JsonNode[] some = answers.OfType<JsonNode>().ToArray();
        return some.Length == 0 ? null : new JsonArray(some);
    }

    private async Task<JsonNode?> TakeAsync(JsonNode? said)
    {
        if (said is not JsonObject o || Text(o["method"]) is not { } method) return said is JsonObject a && a["id"] is not null && (a.ContainsKey("result") || a.ContainsKey("error")) ? null : Wrong(null, BadRequest, "Invalid request");
        JsonNode? id = o["id"]?.DeepClone();
        JsonObject with = o["params"] as JsonObject ?? [];
        if (id is null)
        {
            if (method == "notifications/cancelled" && with["requestId"] is { } which && _running.TryGetValue(which.ToJsonString(), out CancellationTokenSource? stop)) await stop.CancelAsync().ConfigureAwait(false);
            return null;
        }

        if (method == "initialize") return Greet(id, with);
        var meta = with["_meta"] as JsonObject;
        string? asked = Text(meta?[VersionKey]);
        bool modern = asked is not null;
        if (modern && asked != Now) return Wrong(id, BadVersion, "Unsupported protocol version", new JsonObject { ["supported"] = Versions(), ["requested"] = asked });
        if (modern ? meta![AbilitiesKey] is not JsonObject : !_greeted) return Wrong(id, BadParams, $"_meta needs {VersionKey} and {AbilitiesKey}", new JsonObject { ["supported"] = Versions() });

        switch (method)
        {
            case "server/discover" when modern:
                return Right(id, modern, new JsonObject { ["supportedVersions"] = Versions(), ["capabilities"] = Abilities(), ["instructions"] = instructions, ["ttlMs"] = 3_600_000, ["cacheScope"] = "public" });
            case "ping" when !modern:
                return Right(id, modern, []);
            case "tools/list":
                var list = new JsonObject { ["tools"] = new JsonArray([.. tools.Select(Shown)]) };
                if (modern) { list["ttlMs"] = 3_600_000; list["cacheScope"] = "public"; }
                return Right(id, modern, list);
            case "tools/call":
                return await CallAsync(id, modern, with).ConfigureAwait(false);
            default:
                return Wrong(id, NoMethod, $"Method not found: {method}");
        }
    }

    private async Task<JsonNode?> CallAsync(JsonNode id, bool modern, JsonObject with)
    {
        string? wanted = Text(with["name"]);
        if (tools.FirstOrDefault(t => t.Name == wanted) is not { } tool) return Wrong(id, BadParams, $"Unknown tool: {wanted}");
        if (with["arguments"] is not (null or JsonObject)) return Wrong(id, BadParams, "arguments has to be an object");
        using var stop = new CancellationTokenSource();
        string key = id.ToJsonString();
        if (!_running.TryAdd(key, stop)) return Wrong(id, BadRequest, "There is already a request with that id");
        McpAnswer answer;
        try { answer = await Task.Run(() => tool.Run(with["arguments"] as JsonObject ?? [], stop.Token), stop.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return null; }  // nobody waits for it
        catch (Exception ex) { answer = new McpAnswer(ex.Message, Bad: true); }                  // it is the tool that failed, and who called it can read why
        finally { _running.TryRemove(key, out _); }
        return Right(id, modern, new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = answer.Text }), ["isError"] = answer.Bad });
    }

    private JsonObject Greet(JsonNode id, JsonObject with)
    {
        _greeted = true;
        string? asked = Text(with["protocolVersion"]);
        return Right(id, modern: false, new JsonObject
        {
            ["protocolVersion"] = Before.Contains(asked) ? asked : Before[0],
            ["capabilities"] = Abilities(),
            ["serverInfo"] = Who(),
            ["instructions"] = instructions,
        });
    }

    private static JsonNode Shown(McpTool t) => new JsonObject
    {
        ["name"] = t.Name,
        ["title"] = t.Title,
        ["description"] = t.Description,
        ["inputSchema"] = t.Schema.DeepClone(),
        ["annotations"] = new JsonObject { ["readOnlyHint"] = t.Reads },
    };

    private JsonObject Who() => new() { ["name"] = name, ["version"] = version };
    private static JsonObject Abilities() => new() { ["tools"] = new JsonObject() };
    private static JsonArray Versions() => new([.. new[] { Now }.Concat(Before).Select(v => (JsonNode)JsonValue.Create(v)!)]);
    private static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    private JsonObject Right(JsonNode id, bool modern, JsonObject result)
    {
        if (modern) { result["resultType"] = "complete"; result["_meta"] = new JsonObject { [ServerKey] = Who() }; }
        return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
    }

    private static JsonObject Wrong(JsonNode? id, int code, string message, JsonNode? data = null)
    {
        var error = new JsonObject { ["code"] = code, ["message"] = message };
        if (data is not null) error["data"] = data;
        return new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = error };
    }
}
