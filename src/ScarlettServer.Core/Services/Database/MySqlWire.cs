using System.Buffers.Binary;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace ScarlettServer.Services.Database;

/// <summary>The conversation with a MySQL or MariaDB server, packet by packet, as its documentation describes it.</summary>
internal sealed class MySqlWire : IDisposable
{
    private const uint FoundRows = 2, LongPassword = 1, LongFlag = 4, WithDatabase = 8, Protocol41 = 0x200, Ssl = 0x800, Transactions = 0x2000, SecureConnection = 0x8000, PluginAuth = 0x80000;
    private const int Largest = 0xFFFFFF, MaxAnswer = 256 << 20;

    private readonly TcpClient _tcp;
    private Stream _stream;
    private byte _sequence;

    public string Version { get; private set; } = "";
    public bool NoBackslashes { get; set; }

    public MySqlWire(MySqlAddress to, TimeSpan patience)
    {
        _tcp = new TcpClient { NoDelay = true, ReceiveTimeout = (int)patience.TotalMilliseconds, SendTimeout = (int)patience.TotalMilliseconds };
        try
        {
            using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                try { _tcp.ConnectAsync(to.Host, to.Port, limit.Token).AsTask().GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { throw new SqlException($"{to.Host}:{to.Port} does not answer"); }
            }
            _stream = _tcp.GetStream();
            Greet(to);
        }
        catch { _tcp.Dispose(); throw; }
    }

    // ---------------------------------------------------------------- entering

    private void Greet(MySqlAddress to)
    {
        var p = new Packet(Receive());
        if (p.Peek == 0xFF) throw p.Error();
        if (p.Byte() != 10) throw new SqlException("that server speaks a protocol that is too old");
        Version = p.UntilZero();
        p.Skip(4);
        byte[] salt = new byte[20];
        p.Take(8).CopyTo(salt);
        p.Skip(1);
        uint offers = (uint)p.Number(2);
        p.Skip(3);  // charset and status
        offers |= (uint)p.Number(2) << 16;
        p.Skip(11);
        p.Take(12).CopyTo(salt.AsSpan(8));
        p.Skip(1);
        string method = p.Left > 0 ? p.UntilZero() : "mysql_native_password";

        uint wants = LongPassword | FoundRows | LongFlag | WithDatabase | Protocol41 | Transactions | SecureConnection | PluginAuth;
        if (to.Tls)
        {
            if ((offers & Ssl) == 0) throw new SqlException("the connection string asks for ssl, and that server does not have it");
            wants |= Ssl;
            Send(Hello(wants));
            var tls = new SslStream(_stream, false, to.AnyCertificate ? (_, _, _, _) => true : null);
            tls.AuthenticateAsClient(to.Host);
            _stream = tls;
        }
        byte[] proof = Proof(method, to.Password, salt);
        Send([.. Hello(wants), .. Zero(to.User), (byte)proof.Length, .. proof, .. Zero(to.Database), .. Zero(method)]);
        while (true)
        {
            p = new Packet(Receive());
            switch (p.Byte())
            {
                case 0: return;
                case 0xFF: throw new Packet(p.All).Error();
                case 0xFE:
                    method = p.UntilZero();
                    p.Take(Math.Min(20, p.Left)).CopyTo(salt);
                    Send(Proof(method, to.Password, salt));
                    break;
                case 1 when p.Left > 0 && p.Peek == 3: break;  // it knew the password: the OK comes next
                case 1 when p.Left > 0 && p.Peek == 4:
                    if (to.Tls) { Send(Zero(to.Password)); break; }
                    Send([2]);
                    var key = new Packet(Receive());
                    key.Skip(1);
                    using (var rsa = RSA.Create())
                    {
                        rsa.ImportFromPem(Encoding.ASCII.GetString(key.Rest()));
                        byte[] secret = Zero(to.Password);
                        for (int i = 0; i < secret.Length; i++) secret[i] ^= salt[i % 20];
                        Send(rsa.Encrypt(secret, RSAEncryptionPadding.OaepSHA1));
                    }
                    break;
                default: throw new SqlException("the server asks for a way of entering that is not known");
            }
        }
    }

    private static byte[] Hello(uint wants)
    {
        byte[] b = new byte[32];
        BinaryPrimitives.WriteUInt32LittleEndian(b, wants);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 1 << 30);
        b[8] = 45;  // utf8mb4
        return b;
    }

    private static byte[] Zero(string s) => Encoding.UTF8.GetBytes(s + "\0");

    private static byte[] Proof(string method, string password, byte[] salt)
    {
        if (password.Length == 0) return [];
        byte[] word = Encoding.UTF8.GetBytes(password);
        switch (method)
        {
            case "mysql_native_password":
                byte[] once = SHA1.HashData(word), mix = SHA1.HashData([.. salt, .. SHA1.HashData(once)]);
                for (int i = 0; i < once.Length; i++) once[i] ^= mix[i];
                return once;
            case "caching_sha2_password":
                byte[] first = SHA256.HashData(word), other = SHA256.HashData([.. SHA256.HashData(first), .. salt]);
                for (int i = 0; i < first.Length; i++) first[i] ^= other[i];
                return first;
            default: throw new SqlException($"the user enters with '{method}', that is not supported: use mysql_native_password or caching_sha2_password");
        }
    }

    // ---------------------------------------------------------------- packets

    /// <summary>A question starts the count of the packets again.</summary>
    public void Ask(byte command, ReadOnlySpan<byte> body)
    {
        _sequence = 0;
        byte[] all = new byte[body.Length + 1];
        all[0] = command;
        body.CopyTo(all.AsSpan(1));
        Send(all);
    }

    public void Send(ReadOnlySpan<byte> body)
    {
        while (true)
        {
            ReadOnlySpan<byte> part = body[..Math.Min(body.Length, Largest)];
            byte[] packet = new byte[part.Length + 4];
            BinaryPrimitives.WriteInt32LittleEndian(packet, part.Length);
            packet[3] = _sequence++;
            part.CopyTo(packet.AsSpan(4));
            _stream.Write(packet);
            body = body[part.Length..];
            if (part.Length < Largest) break;
        }
        _stream.Flush();
    }

    public byte[] Receive()
    {
        byte[] all = [];
        byte[] head = new byte[4];
        while (true)
        {
            _stream.ReadExactly(head);
            int length = head[0] | head[1] << 8 | head[2] << 16;
            _sequence = (byte)(head[3] + 1);
            if (all.Length + length > MaxAnswer) throw new IOException("the answer is too long");
            int at = all.Length;
            Array.Resize(ref all, at + length);
            _stream.ReadExactly(all, at, length);
            if (length < Largest) return all;
        }
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _tcp.Dispose();
    }

    /// <summary>Reads what a packet has inside.</summary>
    internal sealed class Packet(byte[] all)
    {
        private int _at;
        public byte[] All => all;
        public int Left => all.Length - _at;
        public byte Peek => _at < all.Length ? all[_at] : throw new IOException("the server sent an empty packet");
        public byte Byte() => Take(1)[0];
        public void Skip(int n) => Take(n);
        public ReadOnlySpan<byte> Take(int n)
        {
            if (n < 0 || n > Left) throw new IOException("the server sent a packet that is cut");
            _at += n;
            return all.AsSpan(_at - n, n);
        }
        public byte[] Rest() => Take(Left).ToArray();

        public ulong Number(int bytes)
        {
            ulong v = 0;
            ReadOnlySpan<byte> b = Take(bytes);
            for (int i = 0; i < bytes; i++) v |= (ulong)b[i] << (8 * i);
            return v;
        }

        public ulong Long() => Byte() switch { 0xFC => Number(2), 0xFD => Number(3), 0xFE => Number(8), 0xFB or 0xFF => throw new IOException("the server sent a length that is not one"), var small => small };
        public byte[]? Field() { if (Peek != 0xFB) return Take(checked((int)Long())).ToArray(); _at++; return null; }

        public string UntilZero()
        {
            int end = Array.IndexOf(all, (byte)0, _at);
            if (end < 0) end = all.Length;
            string s = Encoding.UTF8.GetString(all, _at, end - _at);
            _at = Math.Min(end + 1, all.Length);
            return s;
        }

        /// <summary>From an error packet, whole.</summary>
        public SqlException Error()
        {
            _at = 3;
            if (Left > 0 && Peek == '#') Skip(6);
            return new SqlException(Encoding.UTF8.GetString(Rest()));
        }
    }
}
