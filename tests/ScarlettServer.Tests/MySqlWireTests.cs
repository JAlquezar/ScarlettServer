using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using ScarlettServer.Services.Database;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The MySQL protocol against a server written here from its documentation: it checks the password as a real one does.</summary>
public sealed class MySqlWireTests
{
    internal sealed class FakeMySql : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly string _method, _password;
        private readonly bool _known, _switches;
        private readonly byte[] _salt = [.. Enumerable.Range(1, 20).Select(i => (byte)(i * 7 % 120 + 1))];
        public readonly List<string> Asked = [];
        public bool Entered;
        public Func<string, byte[][]> Answer = _ => [[0, 1, 0, 2, 0, 0, 0]];

        public FakeMySql(string method, string password, bool known = false, bool switches = false)
        {
            (_method, _password, _known, _switches) = (method, password, known, switches);
            _listener.Start();
            _ = Task.Run(Serve);
        }

        public MySqlAddress Address(string password) => new("127.0.0.1", ((IPEndPoint)_listener.LocalEndpoint).Port, "ana", password, "game", false, false);

        private async Task Serve()
        {
            while (true)
            {
                TcpClient c;
                try { c = await _listener.AcceptTcpClientAsync(); } catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { return; }
                using (c)
                    try { Talk(c.GetStream()); } catch (IOException) { /* the client left */ }
            }
        }

        private static void Write(Stream s, ref byte sequence, byte[] body)
        {
            byte[] head = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(head, body.Length);
            head[3] = sequence++;
            s.Write([.. head, .. body]);
        }

        private static byte[] Read(Stream s, ref byte sequence)
        {
            var all = new MemoryStream();
            byte[] head = new byte[4];
            int length;
            do
            {
                s.ReadExactly(head);
                length = head[0] | head[1] << 8 | head[2] << 16;
                sequence = (byte)(head[3] + 1);
                byte[] part = new byte[length];
                s.ReadExactly(part);
                all.Write(part);
            } while (length == 0xFFFFFF);
            return all.ToArray();
        }

        private bool Right(string method, ReadOnlySpan<byte> proof)
        {
            // As the server does it: it only knows the hash of the hash.
            byte[] word = Encoding.UTF8.GetBytes(_password);
            if (word.Length == 0) return proof.Length == 0;
            if (method == "mysql_native_password")
            {
                byte[] stored = SHA1.HashData(SHA1.HashData(word)), mix = SHA1.HashData([.. _salt, .. stored]);
                return proof.Length == 20 && SHA1.HashData(proof.ToArray().Zip(mix, (a, b) => (byte)(a ^ b)).ToArray()).SequenceEqual(stored);
            }
            byte[] kept = SHA256.HashData(SHA256.HashData(word)), other = SHA256.HashData([.. kept, .. _salt]);
            return proof.Length == 32 && SHA256.HashData(proof.ToArray().Zip(other, (a, b) => (byte)(a ^ b)).ToArray()).SequenceEqual(kept);
        }

        private void Talk(Stream s)
        {
            byte n = 0;
            string first = _switches ? "sha256_password" : _method;
            Write(s, ref n, [10, .. "8.0.30-fake\0"u8, 1, 0, 0, 0, .. _salt.AsSpan(0, 8), 0, 0xFF, 0xF7, 45, 2, 0, 0xFF, 0x81, 21, .. new byte[10], .. _salt.AsSpan(8), 0, .. Encoding.ASCII.GetBytes((_switches ? "caching_sha2_password" : first) + "\0")]);
            byte[] hello = Read(s, ref n);
            int at = 32;
            string Text(byte[] from, ref int i) { int end = Array.IndexOf(from, (byte)0, i); string t = Encoding.UTF8.GetString(from, i, end - i); i = end + 1; return t; }
            Assert.Equal("ana", Text(hello, ref at));
            int size = hello[at++];
            byte[] proof = hello[at..(at + size)];
            at += size;
            Assert.Equal("game", Text(hello, ref at));
            if (_switches) { Write(s, ref n, [0xFE, .. Encoding.ASCII.GetBytes(_method + "\0"), .. _salt, 0]); proof = Read(s, ref n); }
            bool ok = Right(_method, proof);
            if (_method == "caching_sha2_password" && !_known)
            {
                Write(s, ref n, [1, 4]);
                Assert.Equal([2], Read(s, ref n));
                using var rsa = RSA.Create(2048);
                Write(s, ref n, [1, .. Encoding.ASCII.GetBytes(rsa.ExportSubjectPublicKeyInfoPem())]);
                byte[] secret = rsa.Decrypt(Read(s, ref n), RSAEncryptionPadding.OaepSHA1);
                ok = Encoding.UTF8.GetString(secret.Select((b, i) => (byte)(b ^ _salt[i % 20])).ToArray()) == _password + "\0";
            }
            else if (_method == "caching_sha2_password" && ok) Write(s, ref n, [1, 3]);
            if (!ok) { Write(s, ref n, [0xFF, 0x15, 0x04, .. "#28000Access denied for user 'ana'"u8]); return; }
            Entered = true;
            Write(s, ref n, [0, 0, 0, 2, 0, 0, 0]);
            while (true)
            {
                byte[] ask = Read(s, ref n);
                if (ask.Length == 0) { lock (Asked) Asked.Add(""); Write(s, ref n, [0, 0, 0, 2, 0, 0, 0]); continue; }
                if (ask[0] == 1) return;
                string sql = Encoding.UTF8.GetString(ask, 1, ask.Length - 1);
                lock (Asked) Asked.Add(sql);
                foreach (byte[] packet in Answer(sql)) Write(s, ref n, packet);
            }
        }

        public void Dispose() => _listener.Stop();
    }

    [Theory]
    [InlineData("mysql_native_password", true, false)]
    [InlineData("mysql_native_password", true, true)]
    [InlineData("caching_sha2_password", true, false)]
    [InlineData("caching_sha2_password", false, false)]
    public void Enters_WithEachWay_AndOnlyWithItsPassword(string method, bool known, bool switches)
    {
        using var server = new FakeMySql(method, "s3cret ñ", known, switches);
        using (var s = new MySqlSession(server.Address("s3cret ñ"))) Assert.Equal(1, s.Run("UPDATE t SET a = 1", SqlParameters.None).Affected);
        Assert.Contains("Access denied", Assert.Throws<SqlException>(() => new MySqlSession(server.Address("other"))).Message);
    }

    [Fact]
    public void Texts_AreEscapedAsTheServerSaysThatItReadsThem()
    {
        using var server = new FakeMySql("mysql_native_password", "p");
        using var s = new MySqlSession(server.Address("p"));
        var nasty = new SqlParameters { List = ["a'; DROP TABLE x; -- \\", 5L, true, null, new byte[] { 1, 255 }] };
        s.Run("SELECT ?, ?, ?, ?, ? -- ?", nasty);
        Assert.Equal("SELECT 'a\\'; DROP TABLE x; -- \\\\', 5, 1, NULL, X'01FF'", server.Asked[^1]);
        server.Answer = _ => [[0, 0, 0, 0x02, 0x02, 0, 0]];  // NO_BACKSLASH_ESCAPES in the state of the answer
        s.Run("SET sql_mode = 'NO_BACKSLASH_ESCAPES'", SqlParameters.None);
        s.Run("SELECT ?", nasty);
        Assert.Equal("SELECT 'a''; DROP TABLE x; -- \\'", server.Asked[^1]);
        s.Run("SELECT @total, @name FROM ??", new SqlParameters { Names = new Dictionary<string, object?> { ["name"] = "n", ["1"] = "odd`table" } });
        Assert.Equal("SELECT @total, 'n' FROM `odd``table`", server.Asked[^1]);
    }

    [Fact]
    public void Rows_LongAnswers_AndAServerThatAsksForAFile()
    {
        static byte[] Field(string t) { byte[] b = Encoding.UTF8.GetBytes(t); return b.Length < 251 ? [(byte)b.Length, .. b] : [0xFD, (byte)b.Length, (byte)(b.Length >> 8), (byte)(b.Length >> 16), .. b]; }
        static byte[] Column(string name, byte type, uint length, int charset = 45) =>
            [.. Field("def"), .. Field(""), .. Field(""), .. Field(""), .. Field(name), .. Field(name), 12, (byte)charset, 0, .. BitConverter.GetBytes(length), type, 0, 0, 0, 0, 0];
        byte[] end = [0xFE, 0, 0, 2, 0];
        using var server = new FakeMySql("mysql_native_password", "");
        using var s = new MySqlSession(server.Address(""));
        string big = new('x', 300_000);
        server.Answer = _ => [[5], Column("n", 3, 11), Column("yes", 1, 1), Column("small", 1, 4), Column("price", 246, 10), Column("text", 252, 9999), end, [.. Field("-7"), .. Field("1"), .. Field("1"), .. Field("2.50"), .. Field(big)], [0xFB, 0xFB, 0xFB, 0xFB, 0xFB], end];
        SqlAnswer a = s.Run("SELECT", SqlParameters.None);
        Assert.Equal(["n", "yes", "small", "price", "text"], a.Columns);
        Assert.Equal([-7L, true, 1L, 2.5, big], a.Rows[0]);
        Assert.All(a.Rows[1], Assert.Null);

        server.Answer = _ => [[0xFB, .. "C:/secret.txt"u8]];
        Assert.Contains("not allowed", Assert.Throws<SqlException>(() => s.Run("LOAD DATA LOCAL INFILE 'x' INTO TABLE t", SqlParameters.None)).Message);
        Assert.Equal("", server.Asked[^1]);  // it got nothing
    }
}
