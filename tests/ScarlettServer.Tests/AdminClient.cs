using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The administration of a server, asked as the panel of another computer does.</summary>
internal sealed class AdminClient(HttpClient http, string key = AdminClient.Key)
{
    public const string Key = "the-key-of-the-tests";

    public static UdpTestServer Server(Action<ScarlettServer.ServerConfig>? configure = null, Action<Services.ServerApiHost>? prepare = null) =>
        new(c => { c.AdminApiKey = Key; configure?.Invoke(c); }, prepare);

    public async Task<(HttpStatusCode Code, JsonElement Body)> Ask(HttpMethod how, string path, HttpContent? body = null, string? actor = null)
    {
        using var ask = new HttpRequestMessage(how, "/api/admin/" + path) { Content = body };
        ask.Headers.Add("X-Admin-Key", key);
        if (actor is not null) ask.Headers.Add("X-Admin-Actor", actor);
        using HttpResponseMessage res = await http.SendAsync(ask);
        string text = await res.Content.ReadAsStringAsync();
        return (res.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement);
    }

    public Task<(HttpStatusCode Code, JsonElement Body)> TryGet(string path) => Ask(HttpMethod.Get, path);
    public Task<(HttpStatusCode Code, JsonElement Body)> TryPost(string path, object body, string? actor = null) => Ask(HttpMethod.Post, path, JsonContent.Create(body), actor);
    public Task<(HttpStatusCode Code, JsonElement Body)> TrySend(string path, byte[] bytes) => Ask(HttpMethod.Post, path, new ByteArrayContent(bytes));

    public async Task<JsonElement> Get(string path) => Good(await TryGet(path), path);
    public async Task<JsonElement> Post(string path, object body, string? actor = null) => Good(await TryPost(path, body, actor), path);
    public async Task<JsonElement> Send(string path, byte[] bytes) => Good(await TrySend(path, bytes), path);

    public async Task<byte[]> Bytes(string path)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, "/api/admin/" + path);
        ask.Headers.Add("X-Admin-Key", key);
        using HttpResponseMessage res = await http.SendAsync(ask);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return await res.Content.ReadAsByteArrayAsync();
    }

    public async Task Refused(HttpStatusCode why, string path, object body)
    {
        (HttpStatusCode code, JsonElement said) = await TryPost(path, body);
        Assert.True(why == code, $"{path}: {code} {said}");
        Assert.NotEqual("", said.GetProperty("message").GetString());
    }

    private static JsonElement Good((HttpStatusCode Code, JsonElement Body) got, string path)
    {
        Assert.True((int)got.Code is >= 200 and < 300, $"{path}: {got.Code} {got.Body}");
        return got.Body;
    }
}
