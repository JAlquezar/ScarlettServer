using System.IO;
using System.Security.Cryptography;
using System.Text;
using Xunit;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The two ciphers of the data packets and how both sides agree on one.</summary>
public sealed class Snet2CipherTests
{
    private const Snet2Caps WithAes = Snet2Caps.AllImplemented | Snet2Caps.AesGcm;
    private static readonly Snet2Tlv Message = new(0x15, [7, 0, 0, 0, 0]);

    private static Snet2SessionKeys SharedKeys() => Snet2Aead.DeriveSessionKeys(
        Enumerable.Range(0, 32).Select(i => (byte)i).ToArray(), Enumerable.Range(0x80, 32).Select(i => (byte)i).ToArray());

    // Calculated with OpenSSL. SelfCheckSnet2Wire of the native client has the same three.
    [Theory]
    [InlineData(Snet2Cipher.AesGcm, false, "5332110344332211080706050403020103006b69aa4aeac154e0699ca0ab2343f60edc147ece2c319a1b")]
    [InlineData(Snet2Cipher.AesGcm, true, "533211034433221108070605040302010300c51ea5f3f18dbe05ae775db8094b120300ce11194a70236d")]
    [InlineData(Snet2Cipher.ChaCha20, false, "533210034433221108070605040302010300831269f43c0edef39753014aacd19ce27d48a5ab4a2cd833")]
    public void DataPacket_SharedVector(Snet2Cipher cipher, bool fromServer, string expected)
    {
        var sender = new Snet2PacketCipher(SharedKeys(), WithAes, isServer: fromServer);
        var receiver = new Snet2PacketCipher(SharedKeys(), WithAes, isServer: !fromServer);
        byte[] packet = sender.Seal(0x11223344, 0x0102030405060708, [Message], cipher);
        Assert.Equal(expected, Convert.ToHexString(packet).ToLowerInvariant());
        Assert.True(receiver.TryOpen(packet, out byte[] plain));
        Assert.Equal("1505000700000000", Convert.ToHexString(plain));
        Assert.False(sender.TryOpen(packet, out _)); // the other direction has other keys
    }

    [Theory]
    [InlineData(Snet2Cipher.AesGcm)]
    [InlineData(Snet2Cipher.ChaCha20)]
    public void DataPacket_AnyChangedByteIsRefused(Snet2Cipher cipher)
    {
        var client = new Snet2PacketCipher(SharedKeys(), WithAes, isServer: false);
        var server = new Snet2PacketCipher(SharedKeys(), WithAes, isServer: true);
        byte[] packet = client.Seal(1, 1, [Message], cipher);
        for (int i = 0; i < packet.Length; i++)
        {
            packet[i] ^= 0x01; // in the byte of the kind, this also turns one cipher into the other
            Assert.False(server.TryOpen(packet, out _), $"byte {i}");
            packet[i] ^= 0x01;
        }
        Assert.True(server.TryOpen(packet, out _));
        for (int size = 0; size < packet.Length; size++) Assert.False(server.TryOpen(packet.AsSpan(0, size), out _));
    }

    [Fact]
    public void WithoutAgreement_AesIsNeitherSentNorAccepted()
    {
        var old = new Snet2PacketCipher(SharedKeys(), Snet2Caps.AllImplemented, isServer: false);
        var server = new Snet2PacketCipher(SharedKeys(), WithAes, isServer: true);
        Assert.False(old.HasAes);
        Assert.Equal((byte)Snet2PacketKind.EncryptedData, old.Seal(1, 1, [Message], Snet2Cipher.AesGcm)[2]);
        Assert.False(old.TryOpen(server.Seal(1, 1, [Message], Snet2Cipher.AesGcm), out _));
    }

    [Theory] // RFC 8439, appendix A.3, and one with every bit set. Checked with OpenSSL.
    [InlineData("02000000000000000000000000000000", "00000000000000000000000000000000", "ffffffffffffffffffffffffffffffff", "03000000000000000000000000000000")]
    [InlineData("02000000000000000000000000000000", "ffffffffffffffffffffffffffffffff", "02000000000000000000000000000000", "03000000000000000000000000000000")]
    [InlineData("01000000000000000000000000000000", "00000000000000000000000000000000", "fffffffffffffffffffffffffffffffff0ffffffffffffffffffffffffffffff11000000000000000000000000000000", "05000000000000000000000000000000")]
    [InlineData("01000000000000000000000000000000", "00000000000000000000000000000000", "fffffffffffffffffffffffffffffffffbfefefefefefefefefefefefefefefe01010101010101010101010101010101", "00000000000000000000000000000000")]
    [InlineData("02000000000000000000000000000000", "00000000000000000000000000000000", "fdffffffffffffffffffffffffffffff", "faffffffffffffffffffffffffffffff")]
    [InlineData("01000000000000000400000000000000", "00000000000000000000000000000000", "e33594d7505e43b900000000000000003394d7505e4379cd01000000000000000000000000000000000000000000000001000000000000000000000000000000", "14000000000000005500000000000000")]
    [InlineData("01000000000000000400000000000000", "00000000000000000000000000000000", "e33594d7505e43b900000000000000003394d7505e4379cd010000000000000000000000000000000000000000000000", "13000000000000000000000000000000")]
    [InlineData("ffffff0ffcffff0ffcffff0ffcffff0f", "ffffffffffffffffffffffffffffffff", "ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff", "900fe32bc15fa8d7bca8efe4c7e37eb1")]
    public void Poly1305_EdgesOfTheField(string r, string s, string message, string expected)
    {
        var mac = new Snet2Poly1305(Convert.FromHexString(r + s));
        mac.UpdatePadded(Convert.FromHexString(message));
        byte[] tag = new byte[16];
        mac.Finish(tag);
        Assert.Equal(expected, Convert.ToHexString(tag).ToLowerInvariant());
    }

    [Fact]
    public void ChaCha20Poly1305_600Messages_LikeOpenSsl()
    {
        using var all = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int i = 0; i < 600; i++)
        {
            byte[] number = BitConverter.GetBytes(i);
            byte[] key = SHA256.HashData([.. Encoding.ASCII.GetBytes("key"), .. number]);
            byte[] nonce = SHA256.HashData([.. Encoding.ASCII.GetBytes("nonce"), .. number])[..12];
            byte[] aad = Enumerable.Repeat((byte)i, i % 37).ToArray();
            byte[] plain = Enumerable.Repeat(i % 3 == 0 ? (byte)0xFF : (byte)(i * 31), i * 7 % 1301).ToArray();
            all.AppendData(Snet2Aead.Seal(key, nonce, aad, plain));
        }
        Assert.Equal("5ac705951eafce5e857d7311c11f5d04e49916b038e7663f0d277ba55d26be40", Convert.ToHexString(all.GetHashAndReset()).ToLowerInvariant());
    }

    [Theory]
    [InlineData("aes", "aes")]
    [InlineData(" AES ", "aes")]
    [InlineData("chacha", "chacha")]
    [InlineData("none", "chacha")]
    [InlineData(null, "chacha")]
    public void Option_AnythingUnknownMeansTheUsualOne(string? text, string expected) => Assert.Equal(expected, CipherOption.Normalize(text));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Console_ChangesTheCipher_WithPlayersInside_AndAnOldClientGoesOn(bool batching)
    {
        await using var srv = new UdpTestServer(c => c.NetBatching = batching);
        string path = Path.Combine(Path.GetTempPath(), $"ss-cipher-{Guid.NewGuid():N}.json");
        bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config, path);
        uint sequence = 0;
        async Task Talk(Snet2UdpClient from, string id, Snet2UdpClient to, double x)
        {
            await Collect(to, 0);
            await from.SendAsync(Movement(id, ++sequence, x));
            // By turns, a movement that nobody follows with another one waits up to 250 ms.
            Assert.Contains(await Collect(to, batching ? 400 : 250), t => IsMovement(t, id, x));
        }
        try
        {
            Assert.Equal("chacha", srv.Config.Cipher);
            Snet2UdpClient now = await srv.EnterAsync("now", "Now"), old = await srv.EnterAsync("old", "Old", 5, caps: Snet2Caps.AllImplemented);
            Assert.True(now.NegotiatedCaps.HasFlag(Snet2Caps.AesGcm));
            Assert.False(old.NegotiatedCaps.HasFlag(Snet2Caps.AesGcm));
            await Talk(now, "now", old, 1);
            Assert.Equal(Snet2Cipher.ChaCha20, now.Cipher); // agreed, but off until the server says so
            uint session = now.SessionId;

            Assert.True(Run("/cipher aes"));
            Assert.Equal("aes", ServerConfigStore.Load(path).Cipher);
            await Talk(old, "old", now, 6);
            Assert.Equal(Snet2Cipher.AesGcm, now.Cipher);
            await Talk(now, "now", old, 2);                 // it answers with the new one and the server understands it
            Assert.Equal(Snet2Cipher.ChaCha20, old.Cipher);
            Snet2UdpClient late = await srv.EnterAsync("late", "Late", 8, caps: Snet2Caps.AllImplemented);
            await Talk(now, "now", late, 3);

            Assert.True(Run("/cipher chacha"));
            await Talk(old, "old", now, 7);
            Assert.Equal(Snet2Cipher.ChaCha20, now.Cipher);
            await Talk(now, "now", old, 4);
            Assert.Equal(session, now.SessionId);           // the same connection all the time
        }
        finally { File.Delete(path); }
    }
}
