using System.Security.Cryptography;

namespace ScarlettServer.Services.Ports;

/// <summary>
/// The question that the hub sends to the port of the game to see whether it arrives, and its answer. It is a datagram apart from SNET2, with
/// another first byte. Only the hub has the key of this server, given in its signed notice: for anybody else the port says nothing, and the
/// answer is as long as the question. The same class is in the hub (Services/Ports/UdpProbe.cs), with the same example in the tests of both.
/// <code>F5 53 50, 1 question or 2 answer, 16 bytes at random, and the first 16 of HMAC-SHA256(key, the 20 before)</code>
/// </summary>
public static class UdpProbe
{
    public const int KeyLength = 32, NonceLength = 16, Length = 4 + NonceLength + TagLength;
    private const int TagLength = 16;
    private const byte Question = 1, Answer = 2;

    public static bool IsProbe(ReadOnlySpan<byte> datagram) => datagram.Length >= 3 && datagram[0] == 0xF5 && datagram[1] == 0x53 && datagram[2] == 0x50;

    public static byte[] Ask(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce) => Build(Question, key, nonce);

    /// <summary>What to answer, or null to somebody who does not have the key.</summary>
    public static byte[]? AnswerTo(ReadOnlySpan<byte> datagram, ReadOnlySpan<byte> key) =>
        IsRight(datagram, Question, key) ? Build(Answer, key, datagram.Slice(4, NonceLength)) : null;

    public static bool IsAnswer(ReadOnlySpan<byte> datagram, ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce) =>
        IsRight(datagram, Answer, key) && datagram.Slice(4, NonceLength).SequenceEqual(nonce);

    private static byte[] Build(byte kind, ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce)
    {
        var d = new byte[Length];
        (d[0], d[1], d[2], d[3]) = (0xF5, 0x53, 0x50, kind);
        nonce.CopyTo(d.AsSpan(4, NonceLength));
        HMACSHA256.HashData(key, d.AsSpan(0, 4 + NonceLength)).AsSpan(0, TagLength).CopyTo(d.AsSpan(4 + NonceLength));
        return d;
    }

    private static bool IsRight(ReadOnlySpan<byte> d, byte kind, ReadOnlySpan<byte> key) =>
        d.Length == Length && IsProbe(d) && d[3] == kind
        && CryptographicOperations.FixedTimeEquals(d[(4 + NonceLength)..], HMACSHA256.HashData(key, d[..(4 + NonceLength)]).AsSpan(0, TagLength));
}
