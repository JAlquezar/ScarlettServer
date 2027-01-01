using System.Buffers.Binary;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The sounds that a resource names with "scarlett_sound": a WAV of 16 bits, or an Opus in its .ogg. The server looks at them when the
/// resource starts, to tell its owner what is wrong and how to change it. Each player looks at them again. The same rules are in
/// SoundFile.h of ScarlettLauncher, with the same examples.
/// </summary>
public static class SoundFile
{
    public const string Setting = "scarlett_sound";
    public const int MostBytes = 8 << 20, MostSeconds = 15 * 60;
    private const int Rate = 48000, MostPacketFrames = 5760, MostPacketBytes = 61440;
    public const string HowTo = "Make it again with ffmpeg: ffmpeg -i yours.mp3 -c:a libopus -b:a 96k sound.ogg";

    /// <param name="Why">Empty when it can be heard.</param>
    public sealed record Found(string Why, double Seconds = 0, bool Opus = false);

    public static Found Check(ReadOnlySpan<byte> file)
    {
        if (file.Length > MostBytes) return new($"it is bigger than {MostBytes >> 20} MB");
        if (file.Length >= 12 && file.StartsWith("RIFF"u8) && file[8..].StartsWith("WAVE"u8)) return Wave(file);
        return file.StartsWith("OggS"u8) ? Ogg(file) : new($"it is neither a WAV nor an Opus. {HowTo}");
    }

    private static Found Wave(ReadOnlySpan<byte> f)
    {
        int channels = 0, rate = 0;
        for (int at = 12; at + 8 <= f.Length;)
        {
            int room = f.Length - at - 8;
            uint says = BinaryPrimitives.ReadUInt32LittleEndian(f[(at + 4)..]);
            ReadOnlySpan<byte> body = f[(at + 8)..];
            if (f[at..].StartsWith("fmt "u8))
            {
                if (says < 16 || says > room) return new("its header is cut");
                int kind = BinaryPrimitives.ReadUInt16LittleEndian(body);
                if (kind == 0xFFFE && says >= 26) kind = BinaryPrimitives.ReadUInt16LittleEndian(body[24..]);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(body[2..]);
                rate = (int)(BinaryPrimitives.ReadUInt32LittleEndian(body[4..]) & 0x7FFFFFFF);
                if (kind != 1 || BinaryPrimitives.ReadUInt16LittleEndian(body[14..]) != 16) return new("a WAV has to be PCM of 16 bits");
                if (channels is < 1 or > 2) return new("it has to have one or two channels");
                if (rate is < 8000 or > 48000) return new("its rate has to be from 8000 to 48000");
            }
            else if (f[at..].StartsWith("data"u8))
            {
                if (channels == 0) return new("its header is cut");
                long frames = Math.Min(says, room) / (channels * 2);
                if (frames == 0) return new("it is empty");
                return frames / rate >= MostSeconds ? new(TooLong) : new("", (double)frames / rate);
            }
            if (says > room) break;
            at += 8 + (int)says + (int)(says & 1);
        }
        return new("it has no sound inside");
    }

    private const string TooLong = "it is longer than 15 minutes", Broken = "one of its packets is broken";

    private static Found Ogg(ReadOnlySpan<byte> f)
    {
        // Of each packet only its beginning is looked at, and how long it is.
        Span<byte> start = stackalloc byte[19];
        int size = 0, number = 0, skip = 0;
        uint stream = 0;
        long frames = 0;
        ulong last = 0;
        bool whole = true, open = false;
        for (int at = 0; at + 27 <= f.Length;)
        {
            ReadOnlySpan<byte> p = f[at..];
            int pieces = p[26], head = 27 + pieces, body = 0;
            if (!p.StartsWith("OggS"u8) || p[4] != 0 || head > p.Length) { whole = false; break; }
            foreach (byte n in p.Slice(27, pieces)) body += n;
            if (head + body > p.Length) { whole = false; break; }
            uint who = BinaryPrimitives.ReadUInt32LittleEndian(p[14..]);
            if (at == 0) stream = who;
            at += head + body;
            if (who != stream) continue;
            if ((p[5] & 1) == 0) { size = 0; open = false; }
            else if (!open) { whole = false; break; }
            int from = head;
            for (int i = 0; i < pieces; i++)
            {
                int n = p[27 + i];
                if (size + n > MostPacketBytes && number != 1) return new(Broken);
                if (size < start.Length) p.Slice(from, Math.Min(n, start.Length - size)).CopyTo(start[size..]);
                size += n;
                from += n;
                open = n == 255;
                if (open) continue;
                string why = Packet(start[..Math.Min(size, start.Length)], number, ref skip, ref frames);
                if (why.Length > 0) return new(why);
                number++;
                size = 0;
            }
            if ((p[5] & 4) != 0) { last = BinaryPrimitives.ReadUInt64LittleEndian(p[6..]); break; }
        }
        if (number == 0) return new("it is cut");
        if (last > 0 && last < (ulong)frames) frames = (long)last;
        return frames <= skip ? new(whole ? "it is empty" : "it is cut") : new("", (double)(frames - skip) / Rate, Opus: true);
    }

    private static string Packet(ReadOnlySpan<byte> start, int number, ref int skip, ref long frames)
    {
        if (number == 0)
        {
            if (start.Length >= 7 && start[1..].StartsWith("vorbis"u8)) return $"it is Vorbis, and only Opus is heard. {HowTo}";
            if (start.Length < 19 || !start.StartsWith("OpusHead"u8)) return $"it is not Opus. {HowTo}";
            if ((start[8] & 0xF0) != 0) return "it is of a version of Opus that is not known";
            if (start[9] is < 1 or > 2 || start[18] != 0) return "it has to have one or two channels";
            skip = BinaryPrimitives.ReadUInt16LittleEndian(start[10..]);
            return "";
        }
        if (number == 1 || start.Length == 0) return "";
        int of = Frames(start);
        if (of == 0) return Broken;
        frames += of;
        return frames > (long)MostSeconds * Rate ? TooLong : "";
    }

    /// <summary>How long a packet of Opus is, as its first bytes say. Zero when they make no sense.</summary>
    private static int Frames(ReadOnlySpan<byte> p)
    {
        int config = p[0] >> 3, count = p[0] & 3;
        int one = config < 12 ? (config & 3) switch { 0 => 480, 1 => 960, 2 => 1920, _ => 2880 } : config < 16 ? 480 << (config & 1) : 120 << (config & 3);
        int all = one * (count == 0 ? 1 : count < 3 ? 2 : p.Length > 1 ? p[1] & 63 : 0);
        return all <= MostPacketFrames ? all : 0;
    }
}
