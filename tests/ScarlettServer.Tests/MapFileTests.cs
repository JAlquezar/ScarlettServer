using System.IO;
using System.Text;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Maps of objects: what is wrong in each line, and how they reach the players.</summary>
public sealed class MapFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "scarlett-map-" + Guid.NewGuid().ToString("N"));
    public void Dispose() => TestFolder.Delete(_dir);

    private string Folder(params (string Path, string Content)[] files)
    {
        foreach ((string path, string content) in files)
        {
            string full = Path.Combine(_dir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
        return _dir;
    }

    /// <summary>The same lines and the same words are in selfcheck_places.cpp of ScarlettLauncher.</summary>
    [Theory]
    [InlineData("object prop_am_bench_01a 10.5 -20 30.25", "")]
    [InlineData("object prop_am_bench_01a 10 20 30 heading 90 solid no distance 80  # a bench", "")]
    [InlineData("object 0xE35F4C932B2E9C3F 10 20 30 turn 0 10 -90", "")]
    [InlineData("light 1 2 3", "")]
    [InlineData("light 1 2 3 color 255 0 10 range 12.5 power 4 distance 90", "")]
    [InlineData("   # only words", "")]
    [InlineData("objet a 1 2 3", "'objet' is not known: a line begins with object, light, hide or show")]
    [InlineData("object", "the name of the model is missing")]
    [InlineData("object ../x 1 2 3", "'../x' is not the name of a model: it has letters, numbers and _, or it is 0x and 16 digits")]
    [InlineData("object 0x12 1 2 3", "'0x12' is not the name of a model: it has letters, numbers and _, or it is 0x and 16 digits")]
    [InlineData("object a 1 2", "'z' needs a number from -50000 to 50000")]
    [InlineData("object a 1,5 2 3", "'x' needs a number from -50000 to 50000, and it has '1,5'")]
    [InlineData("object a 1 2 1e9", "'z' needs a number from -50000 to 50000, and it has '1e9'")]
    [InlineData("object a nan 2 3", "'x' needs a number from -50000 to 50000, and it has 'nan'")]
    [InlineData("object a 1 2 60000", "'z' needs a number from -50000 to 50000, and it has '60000'")]
    [InlineData("object a 1 2 3 heading", "'heading' needs a number from -360 to 360")]
    [InlineData("object a 1 2 3 heading 400", "'heading' needs a number from -360 to 360, and it has '400'")]
    [InlineData("object a 1 2 3 solid maybe", "'solid' is yes or no, and it has 'maybe'")]
    [InlineData("object a 1 2 3 colour red", "an object does not have 'colour': it has heading, turn, solid and distance")]
    [InlineData("light 1 2 3 range 0", "'range' needs a number from 0.5 to 50, and it has '0'")]
    [InlineData("light 1 2 3 color 256 0 0", "'color' needs a number from 0 to 255, and it has '256'")]
    [InlineData("light 1 2 3 solid yes", "a light does not have 'solid': it has color, range, power and distance")]
    [InlineData("hide 0x3505FBFE0F42198F 1 2 3", "")]
    [InlineData("hide prop_am_bench_01a 1 2 3 radius 0.5", "")]
    [InlineData("hide prop_am_bench_01a 1 2 3 radius 80", "'radius' needs a number from 0.1 to 25, and it has '80'")]
    [InlineData("hide prop_am_bench_01a 1 2 3 solid no", "what is hidden does not have 'solid': it has radius")]
    [InlineData("hide", "the name of the model is missing")]
    [InlineData("show int_ufo_1", "")]
    [InlineData("show", "the name of the part is missing")]
    [InlineData("show a.b", "'a.b' is not the name of a part: it has letters, numbers and _, or it is 0x and 16 digits")]
    [InlineData("show a 1", "a part only has its name, and there is '1'")]
    public void EachLine_SaysInWordsWhatIsWrong(string line, string why)
    {
        MapFile.Found found = MapFile.Check(Encoding.UTF8.GetBytes($"scarlett-map 1\n{line}\n"));
        Assert.True(found.IsMap);
        if (why.Length == 0) { Assert.Empty(found.Wrong); return; }
        Assert.Equal($"line 2: {why}", Assert.Single(found.Wrong).ToString());
        Assert.Equal((0, 0), (found.Objects, found.Lights));
    }

    [Fact]
    public void WhatIsNotAMap_AndWhatHasTooMuch_IsToldOnce()
    {
        Assert.False(MapFile.Check("RSC8\0\u0001"u8).IsMap);
        Assert.False(MapFile.Check([]).IsMap);
        Assert.Equal("it is over 1024 KB", Assert.Single(MapFile.Check(new byte[MapFile.MostBytes + 1]).Wrong).ToString());
        string many = "\uFEFF\r\nscarlett-map 1\r\n" + string.Concat(Enumerable.Repeat("object a 1 2 3\r\n", MapFile.MostObjects + 50)) + string.Concat(Enumerable.Repeat("nothing\n", 100));
        MapFile.Found found = MapFile.Check(Encoding.UTF8.GetBytes(many));
        Assert.Equal((true, MapFile.MostObjects, MapFile.MostWrong), (found.IsMap, found.Objects, found.Wrong.Count));
        Assert.Contains("up to 4096 objects", found.Wrong[0].Why);
        Assert.Contains("nothing", found.Wrong[1].Why);
        found = MapFile.Check(Encoding.UTF8.GetBytes("scarlett-map 1\n" + string.Concat(Enumerable.Repeat("hide a 1 2 3\n", 300)) + string.Concat(Enumerable.Repeat("show a\n", 100))));
        Assert.Equal(["line 258: a map has up to 256 pieces hidden: this one and the next ones are left out", "line 366: a map has up to 64 parts of the city: this one and the next ones are left out"], found.Wrong.Select(w => w.ToString()));
    }

    [Fact]
    public void AMap_TravelsWithItsResource_WithoutAnyScript()
    {
        ParsedResourceManifest m = ManifestParser.LoadFromFolder(Folder(
            ("fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'\nscarlett_maps { 'maps/*.map', 'other.txt' }\n"),
            ("maps/a.map", "scarlett-map 1\nobject prop_am_bench_01a 1 2 3\nobject prop_am_bench_01a 1 2\n"), ("maps/b.map", "scarlett-map 1\n"), ("other.txt", "hello"), ("maps/secret.txt", "x")))!;
        Assert.Equal(["maps/a.map", "maps/b.map", "other.txt"], m.Maps);
        var said = new List<string>();
        var packages = new ScriptPackages();
        ScriptPackage package = packages.Build(m, _dir, said.Add)!;
        string[] lines = Encoding.UTF8.GetString(package.Text).Split('\n');
        Assert.Equal(["meta scarlett_map maps/a.map", "meta scarlett_map maps/b.map"], lines.Where(l => l.Contains("scarlett_map")));
        Assert.Equal(2, lines.Count(l => l.StartsWith("file ")));
        Assert.Equal(["maps/a.map: line 3: 'z' needs a number from -50000 to 50000", "other.txt: line 1: a map begins with the line: scarlett-map 1", "other.txt: it is not sent"], said);
        // Who joins later gets the one that the others have, although the file is another one now.
        string sha = lines.First(l => l.EndsWith("maps/a.map") && l.StartsWith("file ")).Split(' ')[1];
        File.WriteAllText(Path.Combine(_dir, "maps", "a.map"), "scarlett-map 1\n");
        using Stream? kept = packages.Open(sha, new ScarlettServer.Services.Downloads.FileDigests());
        Assert.NotNull(kept);
    }
}
