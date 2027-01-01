using System.Buffers.Binary;

namespace ScarlettServer.Services.Net;

/// <summary>The beginning of a posture: when, how and where a body was. The bones come after it and only matter to the games.</summary>
/// <param name="Slot">Who it is, in the numbers of <see cref="PlayerSlots"/>. Only the server writes it.</param>
/// <param name="Rig">Print of the skeleton it belongs to.</param>
public readonly record struct BodyPoseHeader(ushort Slot, uint Seq, uint StampMs, byte StepMs, byte Flags, uint Rig, double X, double Y, double Z, int Shifts, int Joints);

/// <summary>Messages with the real posture of a player. Same layout as BodyPose.h in the client; both sides share a test vector.</summary>
public static class Snet2BodyPose
{
    public const int HeaderBytes = 34, MostBytes = 1100, MostBones = 1024, MostJoints = 160, MostShifts = 10;
    private const double PlaceStep = 0.002;
    private const int PlaceAt = 16, ShiftBytes = 8;

    /// <summary>Reads the beginning, and checks that the rest measures exactly what it says: nothing else travels inside of it.</summary>
    public static bool TryRead(ReadOnlySpan<byte> b, out BodyPoseHeader h)
    {
        h = default;
        if (b.Length is < HeaderBytes or > MostBytes) return false;
        int shifts = b[HeaderBytes - 1];
        if (shifts > MostShifts) return false;
        int at = HeaderBytes;
        for (int i = 0; i < shifts; i++, at += ShiftBytes)
            if (at + ShiftBytes > b.Length || BinaryPrimitives.ReadUInt16LittleEndian(b[at..]) >= MostBones) return false;
        // Which bones it says: so many skipped, so many in a row, until two zeros.
        int joints = 0;
        for (int bone = 0; ;)
        {
            if (at + 2 > b.Length) return false;
            int skip = b[at], run = b[at + 1];
            at += 2;
            if (skip == 0 && run == 0) break;
            bone += skip + run;
            joints += run;
            if (bone > MostBones || joints > MostJoints) return false;
        }
        // One bit for each: five bytes the ones that need detail, and four the rest.
        int bits = (joints + 7) / 8, turns = joints * 4;
        if (at + bits > b.Length) return false;
        for (int i = 0; i < joints; i++) turns += b[at + i / 8] >> (i % 8) & 1;
        if (at + bits + turns != b.Length) return false;
        h = new BodyPoseHeader(BinaryPrimitives.ReadUInt16LittleEndian(b), BinaryPrimitives.ReadUInt32LittleEndian(b[2..]), BinaryPrimitives.ReadUInt32LittleEndian(b[6..]),
            b[10], b[11], BinaryPrimitives.ReadUInt32LittleEndian(b[12..]), ReadPlace(b, 0), ReadPlace(b, 1), ReadPlace(b, 2), shifts, joints);
        return true;
    }

    /// <summary>The same posture with the number of its player.</summary>
    public static byte[] WithSlot(ReadOnlySpan<byte> pose, ushort slot)
    {
        byte[] copy = pose.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(copy, slot);
        return copy;
    }

    /// <summary>The same posture some meters away.</summary>
    public static byte[] Moved(ReadOnlySpan<byte> pose, double dx, double dy)
    {
        byte[] copy = pose.ToArray();
        WritePlace(copy, 0, ReadPlace(pose, 0) + dx);
        WritePlace(copy, 1, ReadPlace(pose, 1) + dy);
        return copy;
    }

    /// <summary>The same posture, said at another moment.</summary>
    public static byte[] At(ReadOnlySpan<byte> pose, uint seq, uint stampMs)
    {
        byte[] copy = pose.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(2), seq);
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(6), stampMs);
        return copy;
    }

    private static double ReadPlace(ReadOnlySpan<byte> b, int axis)
    {
        int at = PlaceAt + 3 * axis;
        return ((b[at] | b[at + 1] << 8 | b[at + 2] << 16) << 8 >> 8) * PlaceStep;
    }

    private static void WritePlace(Span<byte> b, int axis, double meters)
    {
        int at = PlaceAt + 3 * axis, v = (int)Math.Clamp(Math.Round(meters / PlaceStep), -8_388_607, 8_388_607);
        (b[at], b[at + 1], b[at + 2]) = ((byte)v, (byte)(v >> 8), (byte)(v >> 16));
    }
}
