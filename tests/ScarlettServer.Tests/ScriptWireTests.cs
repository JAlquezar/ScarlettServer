using System.Text;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The bytes of the script channel. The same vectors are in selfcheck_scripts.cpp of the launcher.</summary>
public sealed class ScriptWireTests
{
    private static readonly byte[] Digest = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();

    public static TheoryData<string, string> Vectors => new()
    {
        { "begin", "0078563412" },
        { "start", "01046361727a" + "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f" },
        { "stop", "02046361727a" },
        { "event", "03056861c3b16f920103" },
        { "bag", "0406676c6f62616c0573636f7265a13a" },
        { "drop", "0508656e746974793a37" },
        { "convar", "06046d6f7465050068c3b36c61" },
        { "in", "070c0103616263024a6f" },
        { "out", "080c01" },
        { "clientEvent", "21047369676e90" },
        { "clientBag", "2208706c617965723a33036a6f62c0" },
        { "command", "230600726f6c6c2036" },
        { "report", "24046361727a0204626f6f6d" },
    };

    private static ScriptMessage Message(string name) => name switch
    {
        "begin" => new(ScriptMessageKind.Begin, Number: 0x12345678),
        "start" => new(ScriptMessageKind.ResourceStart, "carz") { Data = Digest },
        "stop" => new(ScriptMessageKind.ResourceStop, "carz"),
        "event" => new(ScriptMessageKind.Event, "haño") { Data = [0x92, 1, 3] },
        "bag" => new(ScriptMessageKind.BagSet, "global", "score") { Data = [0xA1, 0x3A] },
        "drop" => new(ScriptMessageKind.BagDrop, "entity:7"),
        "convar" => new(ScriptMessageKind.Convar, "mote", Text: "hóla"),
        "in" => new(ScriptMessageKind.PlayerIn, "Jo", "abc", Number: 268),
        "out" => new(ScriptMessageKind.PlayerOut, Number: 268),
        "clientEvent" => new(ScriptMessageKind.ClientEvent, "sign") { Data = [0x90] },
        "clientBag" => new(ScriptMessageKind.ClientBagSet, "player:3", "job") { Data = [0xC0] },
        "command" => new(ScriptMessageKind.ClientCommand, Text: "roll 6"),
        _ => new(ScriptMessageKind.ResourceReport, "carz", Text: "boom", Number: 2),
    };

    [Theory, MemberData(nameof(Vectors))]
    public void Messages_HaveFixedBytes(string name, string hex)
    {
        ScriptMessage m = Message(name);
        Assert.Equal(hex, Convert.ToHexString(Snet2ScriptWire.Encode(m)).ToLowerInvariant());
        byte[] raw = Convert.FromHexString(hex);
        Assert.True(Snet2ScriptWire.TryDecode(raw, out ScriptMessage back));
        Assert.Equal(m with { Data = [] }, back with { Data = [] });
        Assert.Equal(m.Data, back.Data);
        // Cut anywhere, it is refused or it is shorter: it never breaks.
        for (int n = 0; n < raw.Length; n++) Snet2ScriptWire.TryDecode(raw.AsSpan(0, n), out _);
    }

    [Fact]
    public void LoadScreen_HasFixedBytes()
    {
        const string hex = "0103" + "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f" + "046361727a" + "7b2261223a22c3b1227d";
        byte[] raw = Convert.FromHexString(hex);
        Assert.Equal(hex, Convert.ToHexString(Snet2LoadScreenWire.Encode(new Snet2LoadScreen("carz", Digest, true, true, "{\"a\":\"ñ\"}"))).ToLowerInvariant());
        Assert.True(Snet2LoadScreenWire.TryDecode(raw, out Snet2LoadScreen? s));
        Assert.Equal(("carz", true, true, "{\"a\":\"ñ\"}"), (s!.Resource, s.Manual, s.Cursor, s.Facts));
        Assert.Equal(Digest, s.Digest);
        Assert.Equal(0x2B, (byte)Snet2Tag.LoadScreen);
        for (int n = 0; n < 39; n++) Assert.False(Snet2LoadScreenWire.TryDecode(raw.AsSpan(0, n), out _));
        Assert.Throws<ArgumentException>(() => Snet2LoadScreenWire.Encode(new Snet2LoadScreen("", Digest, false, false, "{}")));
    }

    [Fact]
    public void Hello_AndParts()
    {
        byte[] hello = Snet2ScriptWire.EncodeHello(new Snet2ScriptHello(true, 0xAABBCCDD, 7));
        Assert.Equal("0101ddccbbaa0700", Convert.ToHexString(hello).ToLowerInvariant());
        Assert.True(Snet2ScriptWire.TryDecodeHello(hello, out Snet2ScriptHello h) && h is { On: true, Generation: 0xAABBCCDD, Player: 7, Version: 1 });
        Assert.False(Snet2ScriptWire.TryDecodeHello(hello.AsSpan(0, 7), out _));

        byte[] message = Enumerable.Range(0, 2500).Select(i => (byte)i).ToArray();
        List<byte[]> parts = Snet2ScriptWire.Split(message).ToList();
        Assert.Equal([1, 0, 2], parts.Select(p => (int)p[0]));
        var all = new Snet2ScriptWire.Assembler(4000);
        Assert.Null(all.Add(parts[1]));  // the first one is missing
        Assert.Null(all.Add(parts[0]));
        Assert.Null(all.Add(parts[1]));
        Assert.Equal(message, all.Add(parts[2]));
        Assert.Null(all.Add(parts[2]));

        var small = new Snet2ScriptWire.Assembler(2000);
        foreach (byte[] p in parts) Assert.Null(small.Add(p));
        Assert.Equal([3, 9], Assert.Single(Snet2ScriptWire.Split([9])));
        Assert.Equal(new byte[] { 9 }, small.Add([3, 9]));
    }

    [Fact]
    public void LongNames_AreCut_WithoutBreakingALetter()
    {
        byte[] raw = Snet2ScriptWire.Encode(new ScriptMessage(ScriptMessageKind.ResourceStop, "a" + new string('ñ', 200)));
        Assert.True(Snet2ScriptWire.TryDecode(raw, out ScriptMessage m));
        Assert.Equal("a" + new string('ñ', 127), m.Name);
    }

    [Fact]
    public void MpReader_NeverTrustsWhatItReads()
    {
        var random = new Random(7);
        byte[] good = new MpWriter().Array(6).Int(-70000).Text(new string('x', 300)).Number(2.5).Vector(1, 2, 3).Map(1).Text("k").Bool(true).Raw(MpWriter.Nil).ToArray();
        var r = new MpReader(good);
        Assert.Equal(6, r.ReadArrayHeader());
        Assert.Equal(-70000, r.ReadInt());
        Assert.Equal(300, r.ReadString().Length);
        Assert.Equal(2.5, r.ReadNumber());
        Assert.Equal((1.0, 2.0, 3.0), r.ReadVector());
        Assert.Equal(4, r.ReadRaw().Length);
        Assert.False(r.ReadTruth());
        Assert.True(r.End);
        for (int i = 0; i < 20000; i++)
        {
            byte[] bad = good.AsSpan(0, random.Next(good.Length)).ToArray();
            for (int k = random.Next(4); k > 0 && bad.Length > 0; k--) bad[random.Next(bad.Length)] = (byte)random.Next(256);
            var b = new MpReader(bad);
            try { while (!b.End) b.ReadRaw(); }
            catch (FormatException) { }
        }
        // A short text that says it holds a very long list must not ask for that memory.
        Assert.Throws<FormatException>(() => new MpReader([0xDD, 0x7F, 0xFF, 0xFF, 0xFF]).ReadArrayHeader());
        Assert.Throws<FormatException>(() => new MpReader(Enumerable.Repeat((byte)0x91, 5000).ToArray()).ReadRaw());
    }

    [Fact]
    public void Texts_KeepTheirBytes() =>
        Assert.Equal(Encoding.UTF8.GetBytes("ñ"), new MpReader(MpWriter.One("ñ").AsSpan(1)).ReadBytes().ToArray());
}
