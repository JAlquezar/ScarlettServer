using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ScarlettServer.Services.Net;

public enum Snet2PacketKind : byte
{
    ClientHello = 0x01,
    ServerChallenge = 0x02,
    ClientAuth = 0x03,
    ServerHello = 0x04,
    EncryptedData = 0x10,
}

[Flags]
public enum Snet2Caps : uint
{
    None = 0,
    EncryptedAead = 1u << 0,
    ReliableLanes = 1u << 1,
    QuantizedSync = 1u << 2,
    RoutingBuckets = 1u << 3,
    AreaHostAmbient = 1u << 4,
    VehicleDamageV2 = 1u << 5,
    ClockSync = 1u << 6,
    VoiceOpus48k = 1u << 7,
    EntityRegistryV1 = 1u << 8,
    AllImplemented = EncryptedAead | ReliableLanes | QuantizedSync | RoutingBuckets
        | AreaHostAmbient | VehicleDamageV2 | ClockSync | VoiceOpus48k | EntityRegistryV1,
}

public enum Snet2Tag : byte
{
    Ping = 0x01,
    Pong = 0x02,
    ReliableFrame = 0x03,
    ReliableAck = 0x04,
    NodeMovement = 0x10,
    NodeVehicleDamage = 0x11,
    NodeAppearance = 0x12,
    BucketAssign = 0x13,
    VehicleOwnership = 0x14,
    VoiceOpusFrame = 0x15,
    EntitySpawnReq = 0x16,
    SpawnPermit = 0x17,
    EntityCreate = 0x18,
    EntityDespawn = 0x19,
    EntitySnapshot = 0x1A,
    OwnerClaimReq = 0x1B,
    OwnerTransfer = 0x1C,
    LegacyTextTunnel = 0x20,
}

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
    float AimZ = 0f);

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
    uint[] OutfitItems);

public sealed record Snet2BucketAssign(
    int BucketId,
    string WeatherOverride,
    short HourOverride,
    short MinuteOverride);

public sealed record Snet2VehicleOwnership(
    uint VehNetId,
    string OwnerPlayerId,
    uint Epoch);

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
    public const ushort MinSupportedProtocol = 1;
    public const ushort CurrentProtocol = 2;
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
        byte[] tokBytes = Encoding.UTF8.GetBytes(sessionToken);
        int sigOff = 6 + 16 + 32 + 32 + 32 + 4 + 1 + pidBytes.Length + 1 + tokBytes.Length;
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
        buf[pos++] = (byte)tokBytes.Length; tokBytes.CopyTo(buf.AsSpan(pos)); pos += tokBytes.Length;

        byte[] sig = Snet2Ed25519.Sign(clientEdSeed32, buf.AsSpan(0, pos));
        sig.CopyTo(buf.AsSpan(pos));
        return buf;
    }

    public static bool TryParseClientAuth(
        ReadOnlySpan<byte> raw,
        out ushort chosenProto,
        out byte[] clientNonce16,
        out byte[] cookie32,
        out byte[] clientX25519Pub32,
        out byte[] clientEdPub32,
        out Snet2Caps requestedCaps,
        out string playerId,
        out string sessionToken,
        out ReadOnlySpan<byte> signedBody)
    {
        chosenProto = 0; clientNonce16 = cookie32 = clientX25519Pub32 = clientEdPub32 = Array.Empty<byte>();
        requestedCaps = Snet2Caps.None; playerId = sessionToken = ""; signedBody = default;
        if (raw.Length < 124 + 64 || raw[0] != Magic0 || raw[1] != Magic1 || raw[2] != (byte)Snet2PacketKind.ClientAuth)
            return false;

        chosenProto = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(4, 2));
        clientNonce16 = raw.Slice(6, 16).ToArray();
        cookie32 = raw.Slice(22, 32).ToArray();
        clientX25519Pub32 = raw.Slice(54, 32).ToArray();
        clientEdPub32 = raw.Slice(86, 32).ToArray();
        requestedCaps = (Snet2Caps)BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(118, 4));
        int pos = 122;
        int pidLen = raw[pos++];
        if (pos + pidLen + 1 + 64 > raw.Length) return false;
        playerId = Encoding.UTF8.GetString(raw.Slice(pos, pidLen)); pos += pidLen;
        int tokLen = raw[pos++];
        if (pos + tokLen + 64 > raw.Length) return false;
        sessionToken = Encoding.UTF8.GetString(raw.Slice(pos, tokLen)); pos += tokLen;
        signedBody = raw[..pos];
        ReadOnlySpan<byte> sig = raw.Slice(pos, 64);
        return Snet2Ed25519.Verify(clientEdPub32, signedBody, sig);
    }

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

    public static byte[] SealEncryptedPacket(
        uint sessionId,
        ulong packetSeq,
        ReadOnlySpan<byte> dirIv4,
        ReadOnlySpan<byte> key32,
        IReadOnlyList<Snet2Tlv> tlvs,
        ushort protoVer = CurrentProtocol)
    {
        int innerLen = 0;
        foreach (Snet2Tlv t in tlvs) innerLen += 3 + t.Payload.Length;
        byte[] plain = new byte[innerLen];
        int p = 0;
        foreach (Snet2Tlv t in tlvs)
        {
            plain[p++] = t.Tag;
            BinaryPrimitives.WriteUInt16LittleEndian(plain.AsSpan(p, 2), (ushort)t.Payload.Length);
            p += 2;
            t.Payload.CopyTo(plain.AsSpan(p));
            p += t.Payload.Length;
        }

        byte[] header = new byte[EncryptedHeaderSize];
        header[0] = Magic0; header[1] = Magic1; header[2] = (byte)Snet2PacketKind.EncryptedData; header[3] = (byte)protoVer;
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4, 4), sessionId);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8, 8), packetSeq);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(16, 2), protoVer);

        Span<byte> nonce = stackalloc byte[12];
        Snet2Aead.BuildNonce12(dirIv4, packetSeq, nonce);
        byte[] sealedBody = Snet2Aead.Seal(key32, nonce, header, plain);
        byte[] pkt = new byte[EncryptedHeaderSize + sealedBody.Length];
        header.CopyTo(pkt, 0);
        sealedBody.CopyTo(pkt.AsSpan(EncryptedHeaderSize));
        return pkt;
    }

    public static List<Snet2Tlv> ParseTlvs(ReadOnlySpan<byte> inner)
    {
        var list = new List<Snet2Tlv>();
        int pos = 0;
        while (pos + 3 <= inner.Length)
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
