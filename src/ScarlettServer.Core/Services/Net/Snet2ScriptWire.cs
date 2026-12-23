using System.Buffers.Binary;
using System.Text;

namespace ScarlettServer.Services.Net;

/// <summary>Offer of the server to run client scripts, and the answer of the client. Same layout as ScriptWire.h.</summary>
public readonly record struct Snet2ScriptHello(bool On, uint Generation, ushort Player, byte Version = Snet2ScriptWire.Version);

public enum ScriptMessageKind : byte
{
    /// <summary>First message of each side: what came before it belongs to another generation.</summary>
    Begin = 0,
    ResourceStart = 1, ResourceStop = 2, Event = 3, BagSet = 4, BagDrop = 5, Convar = 6, PlayerIn = 7, PlayerOut = 8,
    ClientEvent = 33, ClientBagSet = 34, ClientCommand = 35, ResourceReport = 36,
}

/// <summary>One message of the script channel. Each kind uses only some of the fields.</summary>
public sealed record ScriptMessage(ScriptMessageKind Kind, string Name = "", string Key = "", string Text = "", uint Number = 0)
{
    /// <summary>MessagePack, or the digest of a package.</summary>
    public byte[] Data { get; init; } = [];
}

/// <summary>The script channel: texts with their length in front, and long messages cut in parts for lane 1.</summary>
public static class Snet2ScriptWire
{
    public const byte Version = 1;
    public const byte Lane = 1;
    public const int PartBytes = 1000;
    public const int DigestBytes = 32;
    private const byte First = 1, Last = 2;

    public static byte[] EncodeHello(Snet2ScriptHello h)
    {
        byte[] b = new byte[8];
        b[0] = h.Version;
        b[1] = h.On ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(2), h.Generation);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), h.Player);
        return b;
    }

    public static bool TryDecodeHello(ReadOnlySpan<byte> b, out Snet2ScriptHello h)
    {
        h = default;
        if (b.Length < 8 || b[0] == 0) return false;
        h = new Snet2ScriptHello(b[1] == 1, BinaryPrimitives.ReadUInt32LittleEndian(b[2..]), BinaryPrimitives.ReadUInt16LittleEndian(b[6..]), b[0]);
        return true;
    }

    public static byte[] Encode(ScriptMessage m)
    {
        var o = new List<byte>(16 + m.Name.Length + m.Key.Length + m.Text.Length + m.Data.Length) { (byte)m.Kind };
        switch (m.Kind)
        {
            case ScriptMessageKind.Begin: Number(4); break;
            case ScriptMessageKind.ResourceStart: Short(m.Name); o.AddRange(m.Data); break;
            case ScriptMessageKind.ResourceStop or ScriptMessageKind.BagDrop: Short(m.Name); break;
            case ScriptMessageKind.Event or ScriptMessageKind.ClientEvent: Short(m.Name); o.AddRange(m.Data); break;
            case ScriptMessageKind.BagSet or ScriptMessageKind.ClientBagSet: Short(m.Name); Short(m.Key); o.AddRange(m.Data); break;
            case ScriptMessageKind.Convar: Short(m.Name); Long(m.Text); break;
            case ScriptMessageKind.PlayerIn: Number(2); Short(m.Key); Short(m.Name); break;
            case ScriptMessageKind.PlayerOut: Number(2); break;
            case ScriptMessageKind.ClientCommand: Long(m.Text); break;
            case ScriptMessageKind.ResourceReport: Short(m.Name); Number(1); Short(m.Text); break;
        }
        return o.ToArray();

        void Number(int bytes) { for (int i = 0; i < bytes; i++) o.Add((byte)(m.Number >> (8 * i))); }
        void Short(string s) { byte[] u = Cut(s, byte.MaxValue); o.Add((byte)u.Length); o.AddRange(u); }
        void Long(string s) { byte[] u = Cut(s, ushort.MaxValue); o.Add((byte)u.Length); o.Add((byte)(u.Length >> 8)); o.AddRange(u); }
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out ScriptMessage m)
    {
        m = new ScriptMessage(ScriptMessageKind.Begin);
        if (b.Length == 0) return false;
        var r = new Cursor(b[1..]);
        var kind = (ScriptMessageKind)b[0];
        switch (kind)
        {
            case ScriptMessageKind.Begin: m = new(kind, Number: r.Number(4)); break;
            case ScriptMessageKind.ResourceStart: m = new(kind, r.Text(1)) { Data = r.Take(DigestBytes).ToArray() }; break;
            case ScriptMessageKind.ResourceStop or ScriptMessageKind.BagDrop: m = new(kind, r.Text(1)); break;
            case ScriptMessageKind.Event or ScriptMessageKind.ClientEvent: m = new(kind, r.Text(1)) { Data = r.Rest() }; break;
            case ScriptMessageKind.BagSet or ScriptMessageKind.ClientBagSet: m = new(kind, r.Text(1), r.Text(1)) { Data = r.Rest() }; break;
            case ScriptMessageKind.Convar: m = new(kind, r.Text(1), Text: r.Text(2)); break;
            case ScriptMessageKind.PlayerIn: { uint n = r.Number(2); string id = r.Text(1); m = new(kind, r.Text(1), id, Number: n); break; }
            case ScriptMessageKind.PlayerOut: m = new(kind, Number: r.Number(2)); break;
            case ScriptMessageKind.ClientCommand: m = new(kind, Text: r.Text(2)); break;
            case ScriptMessageKind.ResourceReport: { string id = r.Text(1); uint state = r.Number(1); m = new(kind, id, Text: r.Text(1), Number: state); break; }
            default: return false;
        }
        return !r.Failed;
    }

    /// <summary>The parts of a message, in order. Lane 1 delivers them in the same one.</summary>
    public static IEnumerable<byte[]> Split(byte[] message)
    {
        for (int at = 0; at == 0 || at < message.Length; at += PartBytes)
        {
            int n = Math.Min(PartBytes, message.Length - at);
            byte[] part = new byte[1 + n];
            part[0] = (byte)((at == 0 ? First : 0) | (at + n >= message.Length ? Last : 0));
            Array.Copy(message, at, part, 1, n);
            yield return part;
        }
    }

    /// <summary>Puts the parts together. One that does not follow the previous one, or a message over the limit, is thrown away whole.</summary>
    public sealed class Assembler(int maxBytes)
    {
        private readonly List<byte> _held = [];
        private bool _open;

        public byte[]? Add(ReadOnlySpan<byte> part)
        {
            if (part.Length == 0) return null;
            if ((part[0] & First) != 0) { _held.Clear(); _open = true; }
            if (!_open) return null;
            if (_held.Count + part.Length - 1 > maxBytes) { _held.Clear(); _open = false; return null; }
            _held.AddRange(part[1..]);
            if ((part[0] & Last) == 0) return null;
            _open = false;
            byte[] whole = _held.ToArray();
            _held.Clear();
            return whole;
        }
    }

    private static byte[] Cut(string s, int max)
    {
        byte[] u = Encoding.UTF8.GetBytes(s);
        if (u.Length <= max) return u;
        int n = max;
        while (n > 0 && (u[n] & 0xC0) == 0x80) n--;
        return u[..n];
    }

    private ref struct Cursor(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _d = data;
        private int _at;
        public bool Failed;

        public ReadOnlySpan<byte> Take(int n)
        {
            if (Failed || n > _d.Length - _at) { Failed = true; return default; }
            ReadOnlySpan<byte> part = _d.Slice(_at, n);
            _at += n;
            return part;
        }
        public uint Number(int bytes) { uint v = 0; int i = 0; foreach (byte b in Take(bytes)) v |= (uint)b << (8 * i++); return v; }
        public string Text(int lengthBytes) => Encoding.UTF8.GetString(Take((int)Number(lengthBytes)));
        public byte[] Rest() => Failed ? [] : Take(_d.Length - _at).ToArray();
    }
}
