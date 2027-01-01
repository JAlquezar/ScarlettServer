using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Security;

public enum JoinProofResult { Valid, Missing, Expired, Invalid }

/// <summary>
/// Proof that whoever joins owns the identity key of the player and chose the session key.
/// Challenges carry their own expiry and MAC, so issuing them stores nothing; only used ones are remembered.
/// </summary>
public sealed class JoinProofService
{
    public static readonly TimeSpan ChallengeLifetime = TimeSpan.FromSeconds(60);
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(32);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _used = new(StringComparer.Ordinal);

    public string IssueChallenge(DateTimeOffset nowUtc)
    {
        string body = nowUtc.ToUnixTimeSeconds().ToString("x8", CultureInfo.InvariantCulture)
            + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        return body + Mac(body);
    }

    /// <summary>Text the identity key signs. The launcher builds the same one.</summary>
    /// <param name="serverKeyHex">The server that the player joins. Empty for the text of the launchers from before.</param>
    public static byte[] BuildMessage(string playerId, string identityKeyHex, string sessionKeyHex, string challenge, string? serverKeyHex = null)
    {
        string who = $"{playerId}\n{identityKeyHex.ToLowerInvariant()}\n{sessionKeyHex.ToLowerInvariant()}\n{challenge}";
        return Encoding.UTF8.GetBytes(string.IsNullOrEmpty(serverKeyHex) ? $"scarlett-join-v1\n{who}" : $"scarlett-join-v2\n{who}\n{serverKeyHex.ToLowerInvariant()}");
    }

    public JoinProofResult Verify(
        string playerId, string? identityKeyHex, string? sessionKeyHex, string? challenge, string? signatureHex,
        DateTimeOffset nowUtc, string? serverKeyHex = null)
    {
        if (string.IsNullOrWhiteSpace(sessionKeyHex) || string.IsNullOrWhiteSpace(challenge) || string.IsNullOrWhiteSpace(signatureHex))
            return JoinProofResult.Missing;
        if (!TryHex(identityKeyHex, 32, out byte[] identityKey) || !TryHex(sessionKeyHex, 32, out _)
            || !TryHex(signatureHex, 64, out byte[] signature) || !IsOwnChallenge(challenge, out DateTimeOffset issued))
            return JoinProofResult.Invalid;
        if (nowUtc - issued > ChallengeLifetime || issued - nowUtc > TimeSpan.FromSeconds(5))
            return JoinProofResult.Expired;
        if (!Snet2Ed25519.Verify(identityKey, BuildMessage(playerId, identityKeyHex!, sessionKeyHex, challenge, serverKeyHex), signature))
            return JoinProofResult.Invalid;

        foreach (var kv in _used)
            if (nowUtc - kv.Value > ChallengeLifetime * 2) _used.TryRemove(kv.Key, out _);
        return _used.TryAdd(challenge, nowUtc) ? JoinProofResult.Valid : JoinProofResult.Expired;
    }

    public static bool TryHex(string? hex, int length, out byte[] bytes)
    {
        bytes = [];
        if (hex is null || hex.Length != length * 2 || !hex.All(char.IsAsciiHexDigit)) return false;
        bytes = Convert.FromHexString(hex);
        return true;
    }

    private bool IsOwnChallenge(string challenge, out DateTimeOffset issued)
    {
        issued = default;
        if (challenge.Length != 72 || !challenge.All(char.IsAsciiHexDigit)) return false;
        string body = challenge[..40];
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Mac(body)), Encoding.ASCII.GetBytes(challenge[40..])))
            return false;
        issued = DateTimeOffset.FromUnixTimeSeconds(long.Parse(body[..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        return true;
    }

    private string Mac(string body) =>
        Convert.ToHexString(HMACSHA256.HashData(_secret, Encoding.ASCII.GetBytes(body)).AsSpan(0, 16)).ToLowerInvariant();
}
