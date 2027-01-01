using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace ScarlettServer.Services.Net;

public readonly record struct Snet2Tlv(byte Tag, byte[] Payload);

public sealed record Snet2MovementNode(
    string PlayerId,
    uint Sequence,
    double X,
    double Y,
    double Z,
    double HeadingRad,
    double VelX,
    double VelY,
    double VelZ,
    float QuatW,
    float QuatX,
    float QuatY,
    float QuatZ,
    int Seat,
    uint VehNetId,
    ulong VehModel,
    ulong PedModel,
    uint WeaponHash,
    int Health,
    int Armour,
    uint CombatFlags,
    float VehSteer,
    float VehFwdSpeed,
    uint VehFlags,
    int BucketId = 0,
    string DisplayName = "",
    byte WantedLevel = 0,
    bool HasRot3 = false,
    float RotPitch = 0f,
    float RotRoll = 0f,
    float RotYaw = 0f,
    bool HasAimTarget = false,
    float AimX = 0f,
    float AimY = 0f,
    float AimZ = 0f,
    /// <summary>Clock of whoever sends it, in milliseconds. Zero when it does not say it.</summary>
    uint StampMs = 0);

public sealed record Snet2VehicleDamageNode(
    uint VehNetId,
    short EngineHp,
    short BodyHp,
    byte TyreMask,
    byte DoorMask,
    byte WindowMask,
    byte[] DeformZones);

public sealed record Snet2AppearanceNode(
    string PlayerId,
    ulong PedModel,
    uint[] OutfitItems)
{
    /// <summary>What the character wears, piece by piece: the piece in the low half and its variant in the high one. Empty from older clients.</summary>
    public ulong[] Worn { get; init; } = [];
}

public sealed record Snet2BucketAssign(
    int BucketId,
    string WeatherOverride,
    short HourOverride,
    short MinuteOverride);

public sealed record Snet2VehicleOwnership(
    uint VehNetId,
    string OwnerPlayerId,
    uint Epoch);

public sealed record Snet2ClientAuth(
    ushort Protocol,
    byte[] Nonce16,
    byte[] Cookie32,
    byte[] ClientXPub,
    byte[] ClientEdPub,
    Snet2Caps RequestedCaps,
    string PlayerId,
    byte[] SessionReference);

public sealed record Snet2VoiceFrame(
    string SenderId,
    uint Sequence,
    byte Channel,
    byte Codec,
    byte[] Payload);

/// <summary>
/// Clean-room binary SNET2 packet encoder/decoder with tolerant TLV parsing,
/// 40-bit smallest-three quaternion packing, and cross-version capability negotiation.
/// </summary>
public static class Snet2Wire
{
    public const byte Magic0 = (byte)'S';
    public const byte Magic1 = (byte)'2';
    public const ushort MinSupportedProtocol = 3;
    public const ushort CurrentProtocol = 3;
    public const int MaxPlayerIdBytes = 64;
    public const int MaxTlvsPerPacket = 64;
    public const int EncryptedHeaderSize = 18; // magic[2] + kind[1] + ver[1] + sid[4] + seq[8] + innerVer[2]
    private const float InvSqrt2 = 0.7071067811865475f;

    public static bool IsSnet2Packet(ReadOnlySpan<byte> raw) =>
        raw.Length >= 4 && raw[0] == Magic0 && raw[1] == Magic1;

    /// <summary>
    /// 40-bit smallest-three quaternion compression: 2-bit largest index + 3x12-bit components LE.
    /// </summary>
    public static void PackQuat40(float w, float x, float y, float z, Span<byte> out5)
    {
        float lenSq = w * w + x * x + y * y + z * z;
        if (!float.IsFinite(lenSq) || lenSq < 1e-8f) { w = 1f; x = y = z = 0f; }
        else { float inv = 1f / MathF.Sqrt(lenSq); w *= inv; x *= inv; y *= inv; z *= inv; }

        ReadOnlySpan<float> c = [w, x, y, z];
        int maxIdx = 0;
        float maxAbs = MathF.Abs(c[0]);
        for (int i = 1; i < 4; i++)
        {
            float a = MathF.Abs(c[i]);
            if (a > maxAbs) { maxAbs = a; maxIdx = i; }
        }
        float sign = c[maxIdx] < 0f ? -1f : 1f;

        uint q0 = 0, q1 = 0, q2 = 0;
        int k = 0;
        for (int i = 0; i < 4; i++)
        {
            if (i == maxIdx) continue;
            float norm = Math.Clamp((c[i] * sign + InvSqrt2) / (2f * InvSqrt2), 0f, 1f);
            uint v12 = (uint)Math.Clamp((int)MathF.Round(norm * 4095f), 0, 4095);
            if (k == 0) q0 = v12;
            else if (k == 1) q1 = v12;
            else q2 = v12;
            k++;
        }

        ulong packed = ((ulong)(uint)maxIdx) | ((ulong)q0 << 2) | ((ulong)q1 << 14) | ((ulong)q2 << 26);
        for (int i = 0; i < 5; i++)
            out5[i] = (byte)((packed >> (8 * i)) & 0xFFUL);
    }

    public static (float W, float X, float Y, float Z) UnpackQuat40(ReadOnlySpan<byte> in5)
    {
        ulong packed = 0;
        for (int i = 0; i < 5; i++)
            packed |= (ulong)in5[i] << (8 * i);

        int maxIdx = (int)(packed & 0x3UL);
        uint q0 = (uint)((packed >> 2) & 0xFFFUL);
        uint q1 = (uint)((packed >> 14) & 0xFFFUL);
        uint q2 = (uint)((packed >> 26) & 0xFFFUL);

        Span<float> c = stackalloc float[4];
        ReadOnlySpan<uint> qs = [q0, q1, q2];
        int k = 0;
        float sumSq = 0f;
        for (int i = 0; i < 4; i++)
        {
            if (i == maxIdx) continue;
            float val = (qs[k++] / 4095f) * (2f * InvSqrt2) - InvSqrt2;
            c[i] = val;
            sumSq += val * val;
        }
        c[maxIdx] = MathF.Sqrt(MathF.Max(0f, 1f - sumSq));
        return (c[0], c[1], c[2], c[3]);
    }

    public static byte[] BuildClientHello(ushort protoMin, ushort protoMax, ReadOnlySpan<byte> nonce16, string buildTag)
    {
        byte[] tagBytes = Encoding.UTF8.GetBytes(buildTag.Length > 32 ? buildTag[..32] : buildTag);
        byte[] buf = new byte[4 + 4 + 16 + 1 + tagBytes.Length];
        buf[0] = Magic0; buf[1] = Magic1; buf[2] = (byte)Snet2PacketKind.ClientHello; buf[3] = (byte)CurrentProtocol;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(4, 2), protoMin);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(6, 2), protoMax);
        nonce16[..16].CopyTo(buf.AsSpan(8, 16));
        buf[24] = (byte)tagBytes.Length;
        tagBytes.CopyTo(buf.AsSpan(25));
        return buf;
    }

    public static bool TryParseClientHello(
        ReadOnlySpan<byte> raw,
        out ushort protoMin,
        out ushort protoMax,
        out byte[] nonce16,
        out string buildTag)
    {
        protoMin = protoMax = 0;
        nonce16 = Array.Empty<byte>();
        buildTag = "";
        if (raw.Length < 25 || raw[0] != Magic0 || raw[1] != Magic1 || raw[2] != (byte)Snet2PacketKind.ClientHello)
            return false;

        protoMin = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(4, 2));
        protoMax = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(6, 2));
        nonce16 = raw.Slice(8, 16).ToArray();
        int tagLen = raw[24];
        if (25 + tagLen <= raw.Length)
            buildTag = Encoding.UTF8.GetString(raw.Slice(25, tagLen));
        return true;
    }

    public static byte[] BuildServerChallenge(ushort chosenProto, ReadOnlySpan<byte> clientNonce16, ReadOnlySpan<byte> cookie32)
    {
        byte[] buf = new byte[6 + 16 + 32];
        buf[0] = Magic0; buf[1] = Magic1; buf[2] = (byte)Snet2PacketKind.ServerChallenge; buf[3] = (byte)chosenProto;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(4, 2), chosenProto);
        clientNonce16[..16].CopyTo(buf.AsSpan(6, 16));
        cookie32[..32].CopyTo(buf.AsSpan(22, 32));
        return buf;
    }

    public static byte[] BuildClientAuth(
        ushort chosenProto,
        ReadOnlySpan<byte> clientNonce16,
        ReadOnlySpan<byte> cookie32,
        ReadOnlySpan<byte> clientX25519Pub32,
        ReadOnlySpan<byte> clientEdPub32,
        Snet2Caps requestedCaps,
        ReadOnlySpan<byte> clientEdSeed32,
        string playerId,
        string sessionToken)
    {
        byte[] pidBytes = Encoding.UTF8.GetBytes(playerId);
        if (pidBytes.Length is 0 or > MaxPlayerIdBytes) throw new ArgumentException("Invalid player id length.", nameof(playerId));
        int sigOff = 122 + 1 + pidBytes.Length + 32;
        byte[] buf = new byte[sigOff + 64];
        buf[0] = Magic0; buf[1] = Magic1; buf[2] = (byte)Snet2PacketKind.ClientAuth; buf[3] = (byte)chosenProto;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(4, 2), chosenProto);
        clientNonce16[..16].CopyTo(buf.AsSpan(6, 16));
        cookie32[..32].CopyTo(buf.AsSpan(22, 32));
        clientX25519Pub32[..32].CopyTo(buf.AsSpan(54, 32));
        clientEdPub32[..32].CopyTo(buf.AsSpan(86, 32));
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(118, 4), (uint)requestedCaps);
        int pos = 122;
        buf[pos++] = (byte)pidBytes.Length; pidBytes.CopyTo(buf.AsSpan(pos)); pos += pidBytes.Length;
        Snet2SessionReference.Compute(sessionToken).CopyTo(buf.AsSpan(pos)); pos += 32;

        byte[] sig = Snet2Ed25519.Sign(clientEdSeed32, buf.AsSpan(0, pos));
        sig.CopyTo(buf.AsSpan(pos));
        return buf;
    }

    /// <summary>Reads the fields only. The caller checks cookie, session and key before the costly signature check.</summary>
    public static bool TryParseClientAuth(ReadOnlySpan<byte> raw, [NotNullWhen(true)] out Snet2ClientAuth? auth)
    {
        auth = null;
        if (raw.Length < 123 || raw[0] != Magic0 || raw[1] != Magic1 || raw[2] != (byte)Snet2PacketKind.ClientAuth)
            return false;
        int pidLen = raw[122];
        if (pidLen is 0 or > MaxPlayerIdBytes || raw.Length != 123 + pidLen + 32 + 64)
            return false;

        int refPos = 123 + pidLen;
        auth = new Snet2ClientAuth(
            BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(4, 2)),
            raw.Slice(6, 16).ToArray(), raw.Slice(22, 32).ToArray(),
            raw.Slice(54, 32).ToArray(), raw.Slice(86, 32).ToArray(),
            (Snet2Caps)BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(118, 4)),
            Encoding.UTF8.GetString(raw.Slice(123, pidLen)),
            raw.Slice(refPos, 32).ToArray());
        return true;
    }

    public static bool VerifyClientAuthSignature(ReadOnlySpan<byte> raw, Snet2ClientAuth auth) =>
        Snet2Ed25519.Verify(auth.ClientEdPub, raw[..^64], raw[^64..]);

    public static byte[] BuildServerHello(
        ushort chosenProto,
        uint sessionId,
        Snet2Caps negotiatedCaps,
        ReadOnlySpan<byte> clientNonce16,
        ReadOnlySpan<byte> serverX25519Pub32,
        ReadOnlySpan<byte> serverEdPub32,
        ReadOnlySpan<byte> clientAuthTranscriptHash32,
        ReadOnlySpan<byte> serverEdSeed32,
        out byte[] fullTranscriptHash32)
    {
        int bodyLen = 6 + 4 + 4 + 16 + 32 + 32 + 32; // 126 bytes
        byte[] buf = new byte[bodyLen + 64];
        buf[0] = Magic0; buf[1] = Magic1; buf[2] = (byte)Snet2PacketKind.ServerHello; buf[3] = (byte)chosenProto;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(4, 2), chosenProto);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(6, 4), sessionId);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(10, 4), (uint)negotiatedCaps);
        clientNonce16[..16].CopyTo(buf.AsSpan(14, 16));
        serverX25519Pub32[..32].CopyTo(buf.AsSpan(30, 32));
        serverEdPub32[..32].CopyTo(buf.AsSpan(62, 32));
        clientAuthTranscriptHash32[..32].CopyTo(buf.AsSpan(94, 32));

        fullTranscriptHash32 = SHA256.HashData(buf.AsSpan(0, bodyLen));
        byte[] sig = Snet2Ed25519.Sign(serverEdSeed32, buf.AsSpan(0, bodyLen));
        sig.CopyTo(buf.AsSpan(bodyLen));
        return buf;
    }

    /// <summary>A data packet with its header and its messages still readable, and room at the end for the seal.</summary>
    public static byte[] LayOutDataPacket(Snet2PacketKind kind, uint sessionId, ulong sequence, IReadOnlyList<Snet2Tlv> tlvs, int sealSize)
    {
        int innerLen = 0;
        for (int i = 0; i < tlvs.Count; i++) innerLen += 3 + tlvs[i].Payload.Length;
        byte[] packet = new byte[EncryptedHeaderSize + innerLen + sealSize];
        packet[0] = Magic0; packet[1] = Magic1; packet[2] = (byte)kind; packet[3] = (byte)CurrentProtocol;
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4, 4), sessionId);
        BinaryPrimitives.WriteUInt64LittleEndian(packet.AsSpan(8, 8), sequence);
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(16, 2), CurrentProtocol);
        int p = EncryptedHeaderSize;
        for (int i = 0; i < tlvs.Count; i++)
        {
            Snet2Tlv t = tlvs[i];
            packet[p++] = t.Tag;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(p, 2), (ushort)t.Payload.Length);
            p += 2;
            t.Payload.CopyTo(packet.AsSpan(p));
            p += t.Payload.Length;
        }
        return packet;
    }

    /// <summary>Groups messages in packets below the usual MTU. One that is larger on its own travels alone.</summary>
    public static IEnumerable<List<Snet2Tlv>> SplitByDatagram(IReadOnlyList<Snet2Tlv> tlvs, int maxInnerBytes = 1200)
    {
        var packet = new List<Snet2Tlv>();
        int size = 0;
        foreach (Snet2Tlv t in tlvs)
        {
            int bytes = 3 + t.Payload.Length;
            if (packet.Count > 0 && (size + bytes > maxInnerBytes || packet.Count >= MaxTlvsPerPacket))
            {
                yield return packet;
                packet = [];
                size = 0;
            }
            packet.Add(t);
            size += bytes;
        }
        if (packet.Count > 0) yield return packet;
    }

    public static List<Snet2Tlv> ParseTlvs(ReadOnlySpan<byte> inner)
    {
        var list = new List<Snet2Tlv>();
        int pos = 0;
        while (pos + 3 <= inner.Length && list.Count < MaxTlvsPerPacket)
        {
            byte tag = inner[pos++];
            ushort len = BinaryPrimitives.ReadUInt16LittleEndian(inner.Slice(pos, 2));
            pos += 2;
            if (pos + len > inner.Length) break;
            list.Add(new Snet2Tlv(tag, inner.Slice(pos, len).ToArray()));
            pos += len;
        }
        return list;
    }
}
