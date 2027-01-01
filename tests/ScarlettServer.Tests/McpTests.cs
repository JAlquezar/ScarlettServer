using System.IO;
using System.Text.Json.Nodes;
using ScarlettServer.Services;
using ScarlettServer.Services.Mcp;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>--mcp: the protocol in both of its ways, and the tools that an assistant has.</summary>
public sealed class McpTests : IDisposable
{
    private const string Meta = "\"_meta\":{\"io.modelcontextprotocol/protocolVersion\":\"2026-07-28\",\"io.modelcontextprotocol/clientCapabilities\":{}}";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "scarlett-mcp-" + Guid.NewGuid().ToString("N"));

    public McpTests() => Directory.CreateDirectory(_dir);
    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Windows cleans its temporary folder by itself. */ }
    }

    /// <summary>A request that says its version.</summary>
    private static string Ask(object id, string method, string with = "") =>
        "{\"jsonrpc\":\"2.0\",\"id\":" + (id is string ? $"\"{id}\"" : id) + ",\"method\":\"" + method + "\",\"params\":{" + Meta + (with.Length > 0 ? "," + with : "") + "}}";

    private static McpTool Tool(string name, Func<JsonObject, CancellationToken, Task<McpAnswer>> run) => new(name, name, "", new JsonObject { ["type"] = "object" }, true, run);

    /// <summary>What it answers to these lines, each answer by its id.</summary>
    private static async Task<List<JsonNode>> Say(IReadOnlyList<McpTool> tools, params string[] lines)
    {
        var output = new StringWriter();
        await new McpServer(tools, "scarlett-server", "1.2.3", "how to").RunAsync(new StringReader(string.Join("\n", lines)), output);
        string[] said = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return [.. said.Select(l => JsonNode.Parse(l)!)];
    }

    private static readonly McpTool[] Two =
    [
        Tool("echo", (a, _) => Task.FromResult(new McpAnswer("said " + a["what"] + "\nand more"))),
        Tool("broken", (_, _) => throw new InvalidOperationException("it cannot")),
    ];

    [Fact]
    public async Task TheGreetingOfTheVersionsBefore()
    {
        List<JsonNode> r = await Say(Two, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"x","version":"1"}}}""",
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""", """{"jsonrpc":"2.0","id":"p","method":"ping"}""", """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            """{"jsonrpc":"2.0","id":3,"method":"resources/list"}""");
        Assert.Equal(4, r.Count);
        Assert.Equal("2025-06-18", (string?)r[0]["result"]!["protocolVersion"]);
        Assert.Equal("1.2.3", (string?)r[0]["result"]!["serverInfo"]!["version"]);
        Assert.NotNull(r[0]["result"]!["capabilities"]!["tools"]);
        Assert.Equal("""{"jsonrpc":"2.0","id":"p","result":{}}""", r[1].ToJsonString());
        Assert.Equal(["echo", "broken"], r[2]["result"]!["tools"]!.AsArray().Select(t => (string?)t!["name"]));
        Assert.Null(r[2]["result"]!["resultType"]);
        Assert.Equal(-32601, (int)r[3]["error"]!["code"]!);
        // A version from the future gets the last one that begins like this.
        r = await Say(Two, """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2031-01-01"}}""");
        Assert.Equal("2025-11-25", (string?)r[0]["result"]!["protocolVersion"]);
    }

    [Fact]
    public async Task EachRequestWithItsVersion()
    {
        List<JsonNode> r = await Say(Two, Ask(1, "server/discover"), Ask(2, "tools/list"),
            """{"jsonrpc":"2.0","id":3,"method":"tools/list"}""", Ask(4, "tools/list").Replace("2026-07-28", "1900-01-01"));
        Assert.Contains("2026-07-28", r[0]["result"]!["supportedVersions"]!.AsArray().Select(v => (string?)v));
        Assert.Equal("how to", (string?)r[0]["result"]!["instructions"]);
        Assert.All(r.Take(2), one => { Assert.Equal("complete", (string?)one["result"]!["resultType"]); Assert.Equal("scarlett-server", (string?)one["result"]!["_meta"]!["io.modelcontextprotocol/serverInfo"]!["name"]); Assert.NotNull(one["result"]!["ttlMs"]); });
        Assert.Equal(-32602, (int)r[2]["error"]!["code"]!);
        Assert.Equal(-32022, (int)r[3]["error"]!["code"]!);
        Assert.Equal("1900-01-01", (string?)r[3]["error"]!["data"]!["requested"]);
    }

    [Fact]
    public async Task AToolThatFails_SaysWhy_AndWhatIsNotUnderstoodStopsNothing()
    {
        string Call(int id, string what) => Ask(id, "tools/call", what);
        List<JsonNode> r = await Say(Two, "this is not json", "7", Call(1, "\"name\":\"echo\",\"arguments\":{\"what\":\"hi\"}"), Call(2, "\"name\":\"broken\""), Call(3, "\"name\":\"nothing\""), Call(4, "\"name\":\"echo\",\"arguments\":[1]"));
        JsonNode Of(int id) => r.Single(x => x["id"] is JsonValue v && v.TryGetValue(out int n) && n == id);
        Assert.Equal([-32700, -32600], r.Where(x => x["id"] is null).Select(x => (int)x["error"]!["code"]!));
        Assert.Equal("said hi\nand more", (string?)Of(1)["result"]!["content"]![0]!["text"]);
        Assert.False((bool)Of(1)["result"]!["isError"]!);
        Assert.Equal("it cannot", (string?)Of(2)["result"]!["content"]![0]!["text"]);
        Assert.True((bool)Of(2)["result"]!["isError"]!);
        Assert.Equal(-32602, (int)Of(3)["error"]!["code"]!);
        Assert.Equal(-32602, (int)Of(4)["error"]!["code"]!);
    }

    [Fact]
    public async Task ACancelledOne_IsNotAnswered()
    {
        McpTool slow = Tool("slow", async (_, ct) => { await Task.Delay(30_000, ct); return new McpAnswer("late"); });
        long began = Environment.TickCount64;
        List<JsonNode> r = await Say([slow], Ask("a", "tools/call", "\"name\":\"slow\""), """{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":"a"}}""",
            Ask("b", "tools/list"));
        Assert.Equal("b", (string?)Assert.Single(r)["id"]);
        Assert.InRange(Environment.TickCount64 - began, 0, 20_000);
    }

    [Fact]
    public void TheGuidesAndTheFunctions_AreInside()
    {
        var shelf = new GuideShelf();
        Assert.Contains(shelf.Sections, s => s is { Guide: "RESOURCES", Title: "A map of objects" });
        Assert.DoesNotContain(shelf.Sections, s => s.Title.StartsWith("A bench, a table", StringComparison.Ordinal));
        Assert.Contains("RESOURCES: Sounds", shelf.Guide("").Text);
        Assert.StartsWith("# Sounds", shelf.Guide("sounds").Text);
        Assert.Contains("RESOURCES: What Scarlett gives you", shelf.Guide("police traffic").Text);
        Assert.True(shelf.Guide("xyzzy plugh").Bad);
        string one = shelf.Function("GetPlayerName").Text;
        Assert.StartsWith("GetPlayerName\n", one);
        Assert.Contains("server: equal(GetPlayerName(player.number), 'Ana')", one);
        Assert.DoesNotContain("](", one);
        Assert.Contains("SetVehicleDoorOpen", shelf.Function("vehicle door").Text);
        Assert.Contains("it does nothing", shelf.Function("GetNameOfZone").Text);
        Assert.True(shelf.Function("NotAFunctionAtAll").Bad);
    }

    [Fact]
    public async Task TheServer_Starts_Obeys_AndItsKeyIsNotRead()
    {
        string config = Path.Combine(_dir, "server-config.json");
        var options = HeadlessServerHost.ParseArgs(["--config", config, "--http-port", $"{UdpTestServer.FreePort(tcp: true)}", "--udp-port", $"{UdpTestServer.FreePort(tcp: false)}", "--visibility", "private", "--admin-key", "the-key-of-the-owner"]);
        var lines = new ServerLines();
        await using var dev = new DevServer(options, lines);
        async Task<McpAnswer> Do(string name, string with = "{}") => await dev.Tools.Single(t => t.Name == name).Run(JsonNode.Parse(with)!.AsObject(), CancellationToken.None);

        Assert.True((await Do("server_command", """{"line":"/players"}""")).Bad);
        McpAnswer made = await Do("resource_new", """{"name":"my-shop"}""");
        Assert.False(made.Bad, made.Text);
        Assert.Contains("fxmanifest.lua", made.Text);
        Assert.True((await Do("resource_new", """{"name":"my-shop"}""")).Bad);
        Assert.False((await Do("resource_check")).Bad);

        McpAnswer started = await Do("server_start");
        Assert.False(started.Bad, started.Text);
        Assert.True((await Do("server_start")).Bad);
        McpAnswer players = await Do("server_command", """{"line":"/players"}""");
        Assert.Contains("Players -> 0", players.Text);
        Assert.True((await Do("server_command", """{"line":"players"}""")).Bad);
        Assert.True((await Do("server_command", """{"line":"/stop"}""")).Bad);
        Assert.Contains("my-shop", (await Do("server_status")).Text);
        lines.Add("the key is the-key-of-the-owner");
        long last = lines.Last;
        Assert.Contains("the key is [hidden]", (await Do("server_log", """{"has":"the key is"}""")).Text);
        Assert.Contains("Nothing new", (await Do("server_log", $$"""{"after":{{last}}}""")).Text);
        Assert.False((await Do("server_stop")).Bad);
        Assert.Contains("not running", (await Do("server_status")).Text);
        Assert.False((await Do("server_start")).Bad);
    }
}
