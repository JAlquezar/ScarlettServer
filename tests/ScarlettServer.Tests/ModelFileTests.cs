using System.IO;
using System.Text;
using ScarlettServer.Services.OwnModels;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The models of a resource: what is wrong in each line, and how they reach the players.</summary>
public sealed class ModelFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "scarlett-model-" + Guid.NewGuid().ToString("N"));
    public void Dispose() => TestFolder.Delete(_dir);

    private const string Flat = "piece\ncorner 0 0 0 0 0 1 0 0\ncorner 1 0 0 0 0 1 1 0\ncorner 0 1 0 0 0 1 0 1\nface 1 2 3\n";
    private static ModelFile.Found Read(string body) => ModelFile.Check(Encoding.UTF8.GetBytes("scarlett-model 1\n" + body));
    private static string Png(int side) => Encoding.Latin1.GetString(new PngImage(side, side, new byte[side * side * 4]).Write());

    private string Folder(params (string Path, string Content)[] files)
    {
        foreach ((string path, string content) in files)
        {
            string full = Path.Combine(_dir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content, Encoding.Latin1);
        }
        return _dir;
    }

    /// <summary>The same lines and the same words are in selfcheck_model.cpp of ScarlettLauncher. Each one goes after a shape that is right.</summary>
    [Theory]
    [InlineData("# only words", "")]
    [InlineData("color 255 0 10", "")]
    [InlineData("picture a-1_b.png  # next to it", "")]
    [InlineData("box -1 -1 0 1 1 2.5", "")]
    [InlineData("box 0 0 0 0.01 0.01 0.01", "")]
    [InlineData("solid", "")]
    [InlineData("corner -64 64 0.0001 -0.577 0.577 0.577 -3.99 3.99", "")]
    [InlineData("vertex 1 2 3", "'vertex' is not known: a line begins with piece, corner, face, box, solid, color or picture")]
    [InlineData("piece hidden", "a piece is only 'piece', or 'piece solid' when it is not seen and stops who touches it")]
    [InlineData("solid 1", "there is something left over: '1'")]
    [InlineData("corner 1 2", "'z' needs a number from -64 to 64")]
    [InlineData("corner 1 2 65 0 0 1 0 0", "'z' needs a number from -64 to 64, and it has '65'")]
    [InlineData("corner 1 2 1e1 0 0 1 0 0", "'z' needs a number from -64 to 64, and it has '1e1'")]
    [InlineData("corner nan 2 1 0 0 1 0 0", "'x' needs a number from -64 to 64, and it has 'nan'")]
    [InlineData("corner 1 2 3 0 0 2 0 0", "'the normal' needs a number from -1 to 1, and it has '2'")]
    [InlineData("corner 1 2 3 0 0 0.1 0 0", "its normal is too short: it says where the surface looks, and it measures 1")]
    [InlineData("corner 1 2 3 0 0 1 4 0", "'u' needs a number from -3.99 to 3.99, and it has '4'")]
    [InlineData("corner 1 2 3 0 0 1 0", "'v' needs a number from -3.99 to 3.99")]
    [InlineData("corner 1 2 3 0 0 1 0 0 7", "there is something left over: '7'")]
    [InlineData("face 1 2", "a face needs three corners of its piece, from 1 to 3")]
    [InlineData("face 1 2 4", "a face needs three corners of its piece, from 1 to 3, and it has '4'")]
    [InlineData("face 0 1 2", "a face needs three corners of its piece, from 1 to 3, and it has '0'")]
    [InlineData("face 1 2 -3", "a face needs three corners of its piece, from 1 to 3, and it has '-3'")]
    [InlineData("face 1 2 2", "the three corners of a face are different ones")]
    [InlineData("box 1 1 1 0 2 2", "a box goes from its lowest corner to its highest one, and each side has a centimetre at least")]
    [InlineData("box 1 1 1 2 2 1.005", "a box goes from its lowest corner to its highest one, and each side has a centimetre at least")]
    [InlineData("color 256 0 0", "'color' needs a number from 0 to 255, and it has '256'")]
    [InlineData("picture", "the picture is a file .png that is next to the model, with letters, numbers, _ and -")]
    [InlineData("picture ../a.png", "the picture is a file .png that is next to the model, with letters, numbers, _ and -, and it has '../a.png'")]
    [InlineData("picture a.dds", "the picture is a file .png that is next to the model, with letters, numbers, _ and -, and it has 'a.dds'")]
    public void EachLine_SaysInWordsWhatIsWrong(string line, string why)
    {
        ModelFile.Found found = Read(Flat + line + "\n");
        if (why.Length == 0) { Assert.Empty(found.Wrong); Assert.Equal((1, 1), (found.Pieces, found.Faces)); return; }
        Assert.Equal($"line 7: {why}", Assert.Single(found.Wrong).ToString());
    }

    /// <summary>Those that depend on what there was before, also with the same words there.</summary>
    [Theory]
    [InlineData("", "it has no pieces")]
    [InlineData("color 1 2 3\n", "it has no pieces")]
    [InlineData("corner 1 2 3 0 0 1 0 0\n", "line 2: the first piece has not begun: it needs a line that says piece")]
    [InlineData("piece\nface 1 2 3\n", "line 3: a face comes after the corners of its piece, and there are not three yet")]
    [InlineData("piece\n", "piece 1 has no faces")]
    [InlineData("piece\npiece\n", "line 3: piece 1 has no faces")]
    [InlineData("color 1 2 3\ncolor 1 2 3\n", "line 3: a model has one color or one picture")]
    [InlineData("color 1 2 3\npicture a.png\n", "line 3: a model has one color or one picture")]
    [InlineData("piece solid\ncorner 0 0 0\ncorner 1 0 0\ncorner 0 1 0\nface 1 2 3\n", "nothing of it is seen: it needs a piece that is not only solid")]
    [InlineData("piece solid\ncorner 0 0 0 0 0 1 0 0\n", "line 3: there is something left over: '0'")]
    [InlineData("piece solid\n", "piece 1 has no faces")]
    [InlineData("piece solid\npiece\n", "line 3: piece 1 has no faces")]
    [InlineData("piece solid\ncorner 0 0 0\nface 1 1 1\n", "line 4: a face comes after the corners of its piece, and there are not three yet")]
    [InlineData("piece\ncorner 0 0 0 0 0 1 0 0\ncorner 0.001 0 0 0 0 1 0 0\ncorner 0 0.001 0 0 0 1 0 0\nface 1 2 3\n", "it is smaller than a centimetre")]
    public void WhatIsMissing_IsToldToo(string body, string why) => Assert.Equal(why, Assert.Single(Read(body).Wrong).ToString());

    [Fact]
    public void WhatIsNotAModel_AndWhatHasTooMuch_IsTold()
    {
        Assert.Equal("line 1: a model begins with the line: scarlett-model 1", Assert.Single(ModelFile.Check("RSC8\0\u0001"u8).Wrong).ToString());
        Assert.False(ModelFile.Check([]).Good);
        Assert.Equal("it is over 4 MB", Assert.Single(ModelFile.Check(new byte[ModelFile.MostBytes + 1]).Wrong).ToString());
        string corner = "corner 1 2 3 0 0 1 0 0\n";
        Assert.Equal("line 129: a piece has up to 126 corners", Read("piece\n" + string.Concat(Enumerable.Repeat(corner, 127))).Wrong[0].ToString());
        Assert.Equal("line 82: a piece has up to 76 faces", Read(Flat + string.Concat(Enumerable.Repeat("face 1 2 3\n", 76))).Wrong[0].ToString());
        Assert.Equal("line 2562: a model has up to 512 pieces", Read(string.Concat(Enumerable.Repeat(Flat, 513))).Wrong[0].ToString());
        Assert.Equal("line 71: a model has up to 64 boxes", Read(Flat + string.Concat(Enumerable.Repeat("box 0 0 0 1 1 1\n", 65))).Wrong[0].ToString());
        string hidden = "piece solid\ncorner 0 0 0\ncorner 1 0 0\ncorner 0 1 0\n" + string.Concat(Enumerable.Repeat("face 1 2 3\n", 64)), full = Flat + string.Concat(Enumerable.Repeat(hidden, 64));
        Assert.Equal((true, 65, 1, 4096), (Read(full).Good, Read(full).Pieces, Read(full).Faces, Read(full).Solid));
        Assert.Equal("line 4363: the solid pieces of a model have up to 4096 faces between all of them", Read(full + "piece solid\ncorner 0 0 0\ncorner 1 0 0\ncorner 0 1 0\nface 1 2 3\n").Wrong[0].ToString());
        Assert.Equal("'solid' makes each one of its faces stop who touches it, and there are up to 4096: it has 4097", Read(full + "solid\n").Wrong[0].ToString());
        Assert.Equal((true, 4033), (Read(Flat + string.Concat(Enumerable.Repeat(hidden, 63)) + "solid\n").Good, Read(Flat + string.Concat(Enumerable.Repeat(hidden, 63)) + "solid\n").Solid));
        Assert.Equal(MapFile.MostWrong, Read(string.Concat(Enumerable.Repeat("nothing\n", 1000))).Wrong.Count);
        ModelFile.Found most = Read(string.Concat(Enumerable.Repeat(Flat, 512)).Replace("\n", "\r\n"));
        Assert.Equal((true, 512, 1536, 512), (most.Good, most.Pieces, most.Corners, most.Faces));
    }

    [Theory]
    [InlineData("models/Arrow.model", "arrow")]
    [InlineData("big_house-2.txt", "big_house-2")]
    [InlineData("models/0x1122334455667788.model", "")]
    [InlineData("models/a b.model", "")]
    [InlineData("models/2big.model", "")]
    public void AModel_IsCalledAsItsFile(string path, string name) => Assert.Equal(name, ModelFile.NameOf(path));

    [Fact]
    public void AModel_TravelsWithItsPicture_AndOneThatIsWrongDoesNot()
    {
        ParsedResourceManifest m = ManifestParser.LoadFromFolder(Folder(
            ("fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nscarlett_models { 'models/*.model' }\nscarlett_model 'other/a.model'\nserver_script 'server.lua'\n"),
            ("server.lua", ""), ("models/a.model", "scarlett-model 1\npicture a.png\n" + Flat), ("models/a.png", Png(16)), ("models/secret.png", Png(16)),
            ("models/b.model", "scarlett-model 1\n" + Flat + "face 1 2 9\n"), ("models/c.model", "scarlett-model 1\npicture c.png\n" + Flat), ("models/c.png", Png(24)),
            ("models/d.model", "scarlett-model 1\npicture none.png\n" + Flat), ("other/a.model", "scarlett-model 1\n" + Flat)))!;
        Assert.Equal(5, m.Models.Count);
        var said = new List<string>();
        string[] lines = Encoding.UTF8.GetString(new ScriptPackages().Build(m, _dir, said.Add)!.Text).Split('\n');
        Assert.Equal(["meta scarlett_model models/a.model", "meta scarlett_model models/c.model", "meta scarlett_model models/d.model"], lines.Where(l => l.Contains("scarlett_model")));
        Assert.Equal(["models/a.model", "models/a.png", "models/c.model", "models/d.model"], lines.Where(l => l.StartsWith("file ")).Select(l => l.Split(' ')[3]).Order(StringComparer.Ordinal));
        Assert.Equal(
        [
            "models/b.model: line 7: a face needs three corners of its piece, from 1 to 3, and it has '9'", "models/b.model: it has something wrong. It is not sent",
            "other/a.model: there is already another model called 'a'. It is not sent",
            "models/c.png: it is 24 x 24, and each side of the picture of a model is 16, 32, 64, 128, 256 or 512. It is not sent", "models/none.png: not found",
        ], said);
    }
}
