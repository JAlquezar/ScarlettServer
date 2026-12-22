using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace ScarlettServer.Services.Net;

/// <summary>What the join step granted: who the session belongs to and which key may use it.</summary>
public sealed record Snet2SessionGrant(string Token, string PlayerId, string Username, byte[] SessionPublicKey)
{
    public byte[] Reference { get; } = Snet2SessionReference.Compute(Token);
    public bool HasKey => SessionPublicKey.Length == 32;
}

/// <summary>
/// Source of truth for UDP sessions. Without an authority the relay accepts nobody.
/// </summary>
public interface ISnet2SessionAuthority
{
    bool TryFindByReference(ReadOnlySpan<byte> reference32, [NotNullWhen(true)] out Snet2SessionGrant? grant);
    bool TryFindByToken(string token, [NotNullWhen(true)] out Snet2SessionGrant? grant);

    /// <summary>True while the session is valid. <paramref name="touch"/> renews it when the player is active over UDP.</summary>
    bool IsActive(string token, bool touch);
}

public static class Snet2SessionReference
{
    private static readonly byte[] Label = Encoding.ASCII.GetBytes("scarlett-snet2-session-v3\0");

    /// <summary>One-way reference sent in the handshake in place of the session token.</summary>
    public static byte[] Compute(string token)
    {
        byte[] tok = Encoding.UTF8.GetBytes(token);
        byte[] msg = new byte[Label.Length + tok.Length];
        Label.CopyTo(msg, 0);
        tok.CopyTo(msg, Label.Length);
        return SHA256.HashData(msg);
    }
}

/// <summary>Standalone authority for the load harness and tests.</summary>
public sealed class InMemorySessionAuthority : ISnet2SessionAuthority
{
    private readonly ConcurrentDictionary<string, Snet2SessionGrant> _grants = new(StringComparer.Ordinal);

    public Snet2SessionGrant Grant(string token, string playerId, string username, byte[]? sessionPublicKey = null)
    {
        var grant = new Snet2SessionGrant(token, playerId, username, sessionPublicKey ?? []);
        _grants[token] = grant;
        return grant;
    }

    public void Revoke(string token) => _grants.TryRemove(token, out _);

    public bool TryFindByReference(ReadOnlySpan<byte> reference32, [NotNullWhen(true)] out Snet2SessionGrant? grant)
    {
        foreach (Snet2SessionGrant g in _grants.Values)
        {
            if (CryptographicOperations.FixedTimeEquals(g.Reference, reference32))
            {
                grant = g;
                return true;
            }
        }
        grant = null;
        return false;
    }

    public bool TryFindByToken(string token, [NotNullWhen(true)] out Snet2SessionGrant? grant) =>
        _grants.TryGetValue(token, out grant);

    public bool IsActive(string token, bool touch) => _grants.ContainsKey(token);
}
