using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Security;

namespace ScarlettServer.Tests;

/// <summary>Joins like the launcher does: fetch a challenge and sign it. Keys are fixed per player id.</summary>
internal static class JoinHelper
{
    public static byte[] IdentitySeedOf(string playerId) => SHA256.HashData(Encoding.UTF8.GetBytes("identity:" + playerId));
    public static byte[] SessionSeedOf(string playerId) => SHA256.HashData(Encoding.UTF8.GetBytes("session:" + playerId));
    public static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    public static async Task<JsonObject> SignAsync(HttpClient http, object body, byte[]? identitySeed = null, byte[]? sessionSeed = null, bool namesServer = true)
    {
        JsonObject json = JsonSerializer.SerializeToNode(body)!.AsObject();
        string playerId = json["playerId"]!.GetValue<string>();
        using JsonDocument ch = JsonDocument.Parse(await http.GetStringAsync("/api/join/challenge"));
        string challenge = ch.RootElement.GetProperty("challenge").GetString()!;
        string? server = namesServer ? ch.RootElement.GetProperty("serverKeyHex").GetString() : null;
        identitySeed ??= IdentitySeedOf(playerId);
        string identityPub = Hex(Snet2Ed25519.GetPublicKey(identitySeed));
        string sessionPub = Hex(Snet2Ed25519.GetPublicKey(sessionSeed ?? SessionSeedOf(playerId)));
        json["publicKeyHex"] = identityPub;
        json["sessionPublicKeyHex"] = sessionPub;
        json["joinChallenge"] = challenge;
        json["identitySignatureHex"] = Hex(Snet2Ed25519.Sign(
            identitySeed, JoinProofService.BuildMessage(playerId, identityPub, sessionPub, challenge, server)));
        if (server is not null) json["serverKeyHex"] = server;
        return json;
    }

    public static async Task<HttpResponseMessage> JoinAsync(
        this HttpClient http, object body, byte[]? identitySeed = null, byte[]? sessionSeed = null) =>
        await http.PostAsJsonAsync("/api/join", await SignAsync(http, body, identitySeed, sessionSeed));
}
