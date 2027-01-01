using System.Buffers.Binary;
using System.IO;
using System.Text;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class PictureFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("scarlett-pictures").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    // The same ones as in selfcheck_picture.cpp.
    private static readonly string[] Good =
    [
        // Rgba
        "89504e470d0a1a0a0000000d49484452000000280000001808060000008884bfc00000000374455874610062dc49a23b0000020e4944415478dad5d741689b651c06f0274dd2356d9ab669daa65b9bcdad6aad7d21ec104103ce" +
        "22a36e507a88a2ef410b96d241d8211ecc61966e94bd507ac8c405c11e4ad920ec500fbe072d3a8a83b2430e9a530fa34c081e7ab1070fe2c1bf4f9a17455c6cbe7682e6e3470edf9ff0f1bcdf93f7fb007e5a294c518a538246" +
        "688c9294a2344dd0244d518634cdd01c652947795aa0255aa602156995d6a9441b646993b6689bca54a11ddaa52aed910fa1da05fafeb35a6a1788908f5ac84f010a12730d9da036e250a89d3a8859873a29425dd44d3dc4fc43" +
        "bd14a33eeaa701e29a8406e9249da2211a26ae53e8349da167e82c9d23ae5de8597a8e9e87bfb6aefe600bf99d8013745a9d134e9b1372da8516fdc10e27ec743a919aebfe6017eaba9d1e27eaf43a31a7ef40e02041460986c9" +
        "4ba58017e261cee7f1b71dc57b50051156ed88aa2ec4550c0935881195c0983a87a41a454a29a4d5794ca89730a9d29852af49465d14ad2ecb8c9a9639f5a66495969c7a4ff26a5616d41559525765597d20059597a2fa4856d5" +
        "0d5957464a6a051bea16ac2a62537d862db5866d751765750f15f5397694c5aefa0a55751f7bea01a34bd54ae2f990561cf9f079993e4a49e49825116f2579015e0bc1ef0e27ec743a11e7d042b038bdd7ff2cc46da7e80c38f1" +
        "462509babf6f2688b65ac4ffa233879ce776d0aadb11d631447502713d8a843e8f119dc698be88a49e46ae2b5b5d0000020e494441544a6ba4f52c26f45599d47999d23724a35744eba2cce83599d3f724abade4f47dc9eb87b2" +
        "a02bb2a41fc9b2fe510a7a5f8afa5759d50159d71129e9b86ce8b362f53836750a5bfa02b6f52594750615fd2e76f43c76750e557d0d7bfa26a37bbf965547b3c4c3ec617ccdccfd0f769257d1a810784221169b2bc4ad437708" +
        "7fb09f25e9ff4b21ea069d93073c94840932f2fa730f1344a481d83f9c3b0ac34b315d089b04a246216ed24898cb18311a63e60a92268f9431489b2226cc5d993456a6cc03c9988a68f383cc987d9933225913919c1996bc1997" +
        "05f38a2c994bb26cde91829997a2f95056cd4d5937b7a564eec886f942acf9169be67b6c99c7d8363fa16c7e43c57462c70c61d7bc88aa79197be60d4657a865d5dd2cf1307b185f33735e4be27b4a25f1355f92b7d0a8108d76" +
        "08dedcdd8b5e1e99ea65f8a310be7a193efd5b21fcc153ce90337cdc9230312e03d0e35e187a9b34ec61962f07ad3686b01d45d4a611b7d348d8598cd83cc6ec0a92760d296b91b60f31611f61d2ee63ca0690b171683b2e33f6" +
        "82ccd98c64edbce4ec35c9db822cd83bb264bf94655b96827d2c45fbb3acda36acdb21946c121bf67558fb36366d165b7611dbf613946d0915fb3576ec77d8b55554ed2fd8b36146f74d2dabbee39026667c47fdfda7b193f086" +
        "efa128f5528cfaa89f0628ee3bde4e9285c747a68fbd14a2e10ef1a442d4259cd3077e07b03c7b7624708a790000000049454e44ae426082",
        // Palette
        "89504e470d0a1a0a0000000d494844520000001300000009040300000022330a020000000f504c544500ff0032cd0a649b2896695ac837a0587c928d0000000274524e5300809b2b4e180000000374455874610062dc49a23b00" +
        "00001c49444154780163606014545236767160106014641400a23d8c02fc4c8240c0b381deefdc0000001d49444154074808302b710aee792828c829c8cf22f8670f540d0309da009dcc0e3c37704f730000000049454e44ae42" +
        "6082",
        // Grey
        "89504e470d0a1a0a0000000d494844520000000a0000000a1000000000f8c94c220000000274524e5307083709d3cd0000000374455874610062dc49a23b0000006e49444154780101d2002dff00000000000000000000000000" +
        "000000000000000001000000c801c801c801c800c801c801c801c801c802000001c802900258032004e805b0057806400708030000021002740358033c0320048404e8044c05b004000001c802e80258032003e803b003200420" +
        "63b22c850000006f49444154032000000003e807d00bb80fa0138817701b581f40232801000004b005b005b004b005b005b004b005b005b002000001c801900258032004e804b0067806400708030000040404e8044c06300514" +
        "06f8065c0740072404000001c802d00398032004e805b006b806400708b61c2bee6ade590e0000000049454e44ae426082",
    ];

    private static byte[] Png(uint w, uint h, byte depth, byte kind, byte[] packed, byte turns = 0, string? more = null)
    {
        byte[] head = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(head, w);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(4), h);
        (head[8], head[9], head[12]) = (depth, kind, turns);
        return [0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, .. Chunk("IHDR", head), .. more is null ? [] : Chunk(more, [1, 2, 3]), .. Chunk("IDAT", packed), .. Chunk("IEND", [])];
    }
    private static byte[] Chunk(string name, byte[] body)
    {
        byte[] all = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes(name), .. body, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(all, body.Length);
        BinaryPrimitives.WriteUInt32BigEndian(all.AsSpan(all.Length - 4), Crc(all.AsSpan(4, body.Length + 4)));
        return all;
    }
    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint c = uint.MaxValue;
        foreach (byte b in data) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; }
        return ~c;
    }

    [Fact]
    public void WhatCanBeUsed_AndWhatIsWrongWithTheRest()
    {
        foreach (string hex in Good) Assert.Equal("", PictureFile.Why(Convert.FromHexString(hex)));
        byte[] good = Convert.FromHexString(Good[0]), empty = [0x78, 0x9C, 3, 0, 0, 0, 0, 1];
        Assert.Equal("it is not a PNG", PictureFile.Why([]));
        Assert.Equal("it is not a PNG", PictureFile.Why("GIF89a"u8));
        Assert.Equal("it is bigger than 512 KB", PictureFile.Why(new byte[PictureFile.MostBytes + 1]));
        Assert.Equal("it is cut short", PictureFile.Why(good.AsSpan(0, good.Length / 2)));
        good[good.Length / 2] ^= 4;
        Assert.Equal("it is broken", PictureFile.Why(good));
        Assert.Equal("each side goes from 8 to 512 points", PictureFile.Why(Png(100000, 100000, 8, 6, empty)));
        Assert.Equal("it is saved in turns (interlaced): save it without that", PictureFile.Why(Png(64, 64, 8, 6, empty, 1)));
        Assert.Equal("its colours are broken", PictureFile.Why(Png(64, 64, 8, 3, empty)));
        Assert.Equal("it needs something that is not known here", PictureFile.Why(Png(64, 64, 8, 6, empty, 0, "ABCD")));
        Assert.Equal("it is broken", PictureFile.Why(Png(64, 64, 8, 6, empty, 0, "abCD")));
    }

    [Fact]
    public void AFileMadeToDoHarm_IsOnlyADrawingOrNot()
    {
        // Much more inside than its measures say.
        using var packed = new MemoryStream();
        using (var write = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true)) write.Write(new byte[50 << 20]);
        Assert.Equal("it is broken", PictureFile.Why(Png(8, 8, 8, 6, packed.ToArray())));
        var random = new Random(5);
        byte[][] seeds = [.. Good.Select(Convert.FromHexString)];
        for (int turn = 0; turn < 20000; turn++)
        {
            byte[] f = [.. seeds[turn % 3]];
            for (int n = random.Next(1, 8); n > 0; n--) f[random.Next(8, f.Length)] = (byte)random.Next(256);
            for (int at = 8; turn % 4 != 0 && at + 12 <= f.Length;)
            {
                uint n = BinaryPrimitives.ReadUInt32BigEndian(f.AsSpan(at));
                if (n > f.Length - at - 12) break;
                BinaryPrimitives.WriteUInt32BigEndian(f.AsSpan(at + 8 + (int)n), Crc(f.AsSpan(at + 4, (int)n + 4)));
                at += (int)n + 12;
            }
            Assert.NotNull(PictureFile.Why(f));
        }
    }

    [Fact]
    public void TheDrawingsOfAManifest_AreLookedAt_BeforeTheyAreSent()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "img"));
        File.WriteAllText(Path.Combine(_dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nscarlett_pictures { 'img/*.png' }\nfiles { 'page.png' }\n");
        File.WriteAllBytes(Path.Combine(_dir, "img", "taxi.png"), Convert.FromHexString(Good[0]));
        File.WriteAllText(Path.Combine(_dir, "img", "photo.png"), "GIF89a");
        File.WriteAllText(Path.Combine(_dir, "page.png"), "for a page");
        ParsedResourceManifest m = ManifestParser.LoadFromFolder(_dir)!;
        var said = new List<string>();
        ScriptPackage package = new ScriptPackages().Build(m, _dir, said.Add)!;
        string text = Encoding.UTF8.GetString(package.Text);
        Assert.Equal(["img/taxi.png", "page.png"], text.Split('\n').Where(l => l.StartsWith("file ")).Select(l => l.Split(' ', 4)[3]).Order());
        Assert.DoesNotContain(PictureFile.Setting, text);
        Assert.Equal("img/photo.png: it is not a PNG. It is not sent", Assert.Single(said));
        Assert.True(ManifestParser.IsForClient(m, "img/taxi.png"));
    }
}
