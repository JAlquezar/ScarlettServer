using System.Buffers.Binary;
using System.IO;
using System.Text;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The sounds of a resource: what can be heard, and what is told to its owner. The same cases are in selfcheck_sound.cpp of ScarlettLauncher.</summary>
public sealed class SoundFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "scarlett-sound-" + Guid.NewGuid().ToString("N"));
    public void Dispose() => TestFolder.Delete(_dir);

    private static byte[] Le(long value, int size) { byte[] all = new byte[8]; BinaryPrimitives.WriteInt64LittleEndian(all, value); return all[..size]; }

    internal static byte[] Wav(int rate, int channels, int samples, int bits = 16) =>
        [.. "RIFF"u8, .. Le(36 + samples * 2, 4), .. "WAVELIST"u8, .. Le(3, 4), .. "abc\0"u8, .. "fmt "u8, .. Le(16, 4), .. Le(1, 2), .. Le(channels, 2), .. Le(rate, 4), .. Le(rate * channels * 2, 4), .. Le(channels * 2, 2), .. Le(bits, 2), .. "data"u8, .. Le(samples * 2, 4), .. new byte[samples * 2]];

    private static byte[] Head(int channels, int skip) => [.. "OpusHead"u8, 1, (byte)channels, .. Le(skip, 2), .. Le(48000, 4), 0, 0, 0];
    private static byte[] Tags(int more = 20) => [.. "OpusTags"u8, .. new byte[more]];
    private static byte[] Level(int size) { byte[] p = new byte[size]; p[0] = 0xF8; return p; }

    private static byte[] Ogg(IEnumerable<byte[]> packets, long last, int cut = 255)
    {
        var pieces = new List<(byte[] Bytes, bool On)>();
        foreach (byte[] p in packets)
            for (int at = 0; at <= p.Length; at += 255) pieces.Add((p[at..Math.Min(p.Length, at + 255)], at > 0));
        var b = new MemoryStream();
        for (int i = 0, page = 0; i < pieces.Count; page++)
        {
            List<(byte[] Bytes, bool On)> here = pieces.GetRange(i, Math.Min(cut, pieces.Count - i));
            i += here.Count;
            bool end = i == pieces.Count;
            b.Write([.. "OggS"u8, 0, (byte)((here[0].On ? 1 : 0) | (page == 0 ? 2 : 0) | (end ? 4 : 0)), .. Le(end ? last : 0, 8), .. Le(7, 4), .. Le(page, 4), .. Le(0, 4), (byte)here.Count, .. here.Select(p => (byte)p.Bytes.Length)]);
            foreach ((byte[] bytes, _) in here) b.Write(bytes);
        }
        return b.ToArray();
    }

    [Fact]
    public void WhatIsASound_IsToldWithItsLength()
    {
        Assert.Equal(new SoundFile.Found("", 1), SoundFile.Check(Wav(24000, 2, 48000)));
        IEnumerable<byte[]> song = [Head(2, 312), Tags(70000), .. Enumerable.Range(0, 50).Select(i => Level(i % 2 == 0 ? 510 : 300))];
        Assert.Equal(new SoundFile.Found("", 47000 / 48000.0, true), SoundFile.Check(Ogg(song, 312 + 47000, 17)));
        byte[] cut = Ogg(song, 312 + 47000, 17)[..^6000];
        Assert.True(SoundFile.Check(cut) is { Why: "", Seconds: > 0.5 and < 0.97 });
    }

    [Fact]
    public void WhatIsNot_SaysWhy_AndHowToChangeIt()
    {
        Assert.StartsWith("it is Vorbis, and only Opus is heard. Make it again with ffmpeg", SoundFile.Check(Ogg([[1, .. "vorbis"u8, .. new byte[23]]], 0)).Why);
        Assert.StartsWith("it is neither a WAV nor an Opus", SoundFile.Check("ID3\u0004"u8).Why);
        Assert.StartsWith("it is neither a WAV nor an Opus", SoundFile.Check([]).Why);
        Assert.Equal("a WAV has to be PCM of 16 bits", SoundFile.Check(Wav(44100, 1, 100, 24)).Why);
        Assert.Equal("it has to have one or two channels", SoundFile.Check(Wav(44100, 3, 99)).Why);
        Assert.Equal("its rate has to be from 8000 to 48000", SoundFile.Check(Wav(96000, 1, 9)).Why);
        Assert.Equal("it is empty", SoundFile.Check(Wav(8000, 1, 0)).Why);
        Assert.Equal("it is bigger than 8 MB", SoundFile.Check(new byte[SoundFile.MostBytes + 1]).Why);
        Assert.Equal("it is longer than 15 minutes", SoundFile.Check(Ogg([Head(1, 0), Tags(), .. Enumerable.Repeat<byte[]>([0x1B, 2], 8000)], 0)).Why);
        Assert.Equal("one of its packets is broken", SoundFile.Check(Ogg([Head(1, 0), Tags(), [0x1B, 63]], 0)).Why);
        Assert.Equal("one of its packets is broken", SoundFile.Check(Ogg([Head(1, 0), Tags(), Level(62000)], 0)).Why);
        Assert.Equal("it has to have one or two channels", SoundFile.Check(Ogg([Head(6, 0), Tags(), Level(40)], 0)).Why);
    }

    [Fact]
    public void AFileMadeToDoHarm_IsOnlyASoundOrNot()
    {
        var random = new Random(11);
        byte[][] seeds = [Ogg([Head(2, 312), Tags(300), .. Enumerable.Range(0, 30).Select(_ => Level(random.Next(60, 260)))], 28000, 9), Wav(22050, 2, 4000)];
        for (int turn = 0; turn < 20000; turn++)
        {
            byte[] f = [.. seeds[turn & 1]];
            for (int n = random.Next(1, 12); n > 0; n--) f[random.Next(random.Next(3) == 0 ? f.Length : 400)] = (byte)(random.Next(4) == 0 ? 255 : random.Next(256));
            SoundFile.Found found = SoundFile.Check(random.Next(5) == 0 ? f.AsSpan(0, random.Next(f.Length)) : f);
            Assert.True(found.Why.Length > 0 || found.Seconds is > 0 and <= SoundFile.MostSeconds);
        }
    }

    [Fact]
    public void TheSoundsOfAManifest_AreLookedAt_BeforeTheyAreSent()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sounds"));
        File.WriteAllText(Path.Combine(_dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nscarlett_sounds { 'sounds/*' }\nfiles { 'page.ogg' }\n");
        File.WriteAllBytes(Path.Combine(_dir, "sounds", "bell.wav"), Wav(48000, 1, 480));
        File.WriteAllText(Path.Combine(_dir, "sounds", "song.mp3"), "ID3");
        File.WriteAllText(Path.Combine(_dir, "page.ogg"), "for a page, that hears more kinds");
        ParsedResourceManifest m = ManifestParser.LoadFromFolder(_dir)!;
        var said = new List<string>();
        ScriptPackage package = new ScriptPackages().Build(m, _dir, said.Add)!;
        string[] files = [.. Encoding.UTF8.GetString(package.Text).Split('\n').Where(l => l.StartsWith("file ")).Select(l => l.Split(' ', 4)[3])];
        Assert.Equal(["page.ogg", "sounds/bell.wav"], files.Order());
        Assert.Equal($"sounds/song.mp3: it is neither a WAV nor an Opus. {SoundFile.HowTo}. It is not sent", Assert.Single(said));
    }
}
