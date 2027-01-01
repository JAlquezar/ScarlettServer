using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

namespace ScarlettServer.Services.Meet;

/// <summary>
/// The question of with which address and port this one is seen from the Internet (STUN, RFC 8489). There are public servers that answer it. It is asked from
/// the same port that is going to be used, because the router gives a different one to each. Besides the question nothing is sent.
/// The same class is in the launcher.
/// </summary>
public sealed class Stun(Action<IPEndPoint, ReadOnlyMemory<byte>> send)
{
    private const uint Magic = 0x2112A442;
    private const int Head = 20;
    public static readonly string[] Usual = ["stun.cloudflare.com:3478", "stun.l.google.com:19302"];

    private readonly ConcurrentDictionary<string, TaskCompletionSource<IPEndPoint>> _asked = new(StringComparer.Ordinal);

    public static bool IsAnswer(ReadOnlySpan<byte> d) => d.Length >= Head && d[0] == 0x01 && d[1] == 0x01 && BinaryPrimitives.ReadUInt32BigEndian(d[4..]) == Magic;

    public static byte[] Ask(ReadOnlySpan<byte> id12)
    {
        var d = new byte[Head];
        d[1] = 0x01;
        BinaryPrimitives.WriteUInt32BigEndian(d.AsSpan(4), Magic);
        id12.CopyTo(d.AsSpan(8));
        return d;
    }

    /// <summary>The address of IPv4 that an answer says.</summary>
    public static bool TryRead(ReadOnlySpan<byte> d, [NotNullWhen(true)] out IPEndPoint? seen)
    {
        seen = null;
        if (!IsAnswer(d)) return false;
        for (ReadOnlySpan<byte> a = d[Head..]; a.Length >= 4;)
        {
            int kind = BinaryPrimitives.ReadUInt16BigEndian(a), length = BinaryPrimitives.ReadUInt16BigEndian(a[2..]), whole = 4 + ((length + 3) & ~3);
            if (a.Length < 4 + length) return false;
            ReadOnlySpan<byte> v = a.Slice(4, length);
            if (kind is 0x0020 or 0x0001 && length == 8 && v[1] == 1)
            {
                uint hide = kind == 0x0020 ? Magic : 0;
                var address = new byte[4];
                BinaryPrimitives.WriteUInt32BigEndian(address, BinaryPrimitives.ReadUInt32BigEndian(v[4..]) ^ hide);
                seen = new IPEndPoint(new IPAddress(address), BinaryPrimitives.ReadUInt16BigEndian(v[2..]) ^ (int)(hide >> 16));
                return seen.Port != 0;
            }
            if (whole > a.Length) return false;
            a = a[whole..];
        }
        return false;
    }

    /// <summary>To give it every datagram that <see cref="IsAnswer"/>.</summary>
    public void Take(ReadOnlySpan<byte> d)
    {
        if (TryRead(d, out IPEndPoint? seen) && _asked.TryGetValue(Convert.ToHexString(d.Slice(8, 12)), out TaskCompletionSource<IPEndPoint>? who)) who.TrySetResult(seen);
    }

    /// <summary>Null when it does not answer in that time.</summary>
    public async Task<IPEndPoint?> AskAsync(IPEndPoint server, TimeSpan patience, CancellationToken ct)
    {
        byte[] id = RandomNumberGenerator.GetBytes(12), ask = Ask(id);
        var answer = new TaskCompletionSource<IPEndPoint>(TaskCreationOptions.RunContinuationsAsynchronously);
        string name = Convert.ToHexString(id);
        _asked[name] = answer;
        try
        {
            for (long until = Environment.TickCount64 + (long)patience.TotalMilliseconds; Environment.TickCount64 < until;)
            {
                send(server, ask);
                if (await Task.WhenAny(answer.Task, Task.Delay(400, ct)) == answer.Task) return await answer.Task;
                ct.ThrowIfCancellationRequested();
            }
            return null;
        }
        finally { _asked.TryRemove(name, out _); }
    }

    /// <summary>As "name:port". Null when the name is not found.</summary>
    public static async Task<IPEndPoint?> FindAsync(string server, CancellationToken ct)
    {
        int colon = server.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(server[(colon + 1)..], out int port) || port is < 1 or > 65535) return null;
        try
        {
            IPAddress[] found = await Dns.GetHostAddressesAsync(server[..colon].Trim(), System.Net.Sockets.AddressFamily.InterNetwork, ct);
            return found.Length > 0 ? new IPEndPoint(found[0], port) : null;
        }
        catch (System.Net.Sockets.SocketException) { return null; }
    }
}
