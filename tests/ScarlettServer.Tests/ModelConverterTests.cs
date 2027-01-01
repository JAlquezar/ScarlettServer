using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.OwnModels;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>From a file of Blender to a model of Scarlett. Nothing here needs the game.</summary>
public sealed class ModelConverterTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("scarlett-models").FullName;
    public void Dispose() => TestFolder.Delete(_dir);

    private ConvertedModel Made(GltfMaker file, string name = "thing") => ModelConverter.Convert(file.Make(), _dir, name);
    private string Refused(GltfMaker file) => Assert.Throws<ModelException>(() => Made(file)).Key;
    private string Refused(byte[] file) => Assert.Throws<ModelException>(() => ModelConverter.Convert(file, _dir, "thing")).Key;

    private static float[][] Lines(ConvertedModel m, string what) =>
        [.. Encoding.UTF8.GetString(m.Text).Split('\n').Where(l => l.StartsWith(what + " ")).Select(l => l.Split(' ')[1..].Select(n => float.Parse(n, CultureInfo.InvariantCulture)).ToArray())];

    /// <summary>The faces with their corners, piece by piece.</summary>
    private static List<(Vector3 At, Vector3 Normal, Vector2 Uv)[]> Faces(ConvertedModel m)
    {
        var all = new List<(Vector3, Vector3, Vector2)[]>();
        var corners = new List<(Vector3, Vector3, Vector2)>();
        foreach (string line in Encoding.UTF8.GetString(m.Text).Split('\n'))
        {
            string[] w = line.Split(' ');
            if (w[0] == "piece") corners.Clear();
            else if (w[0] == "corner") { float[] n = [.. w[1..].Select(v => float.Parse(v, CultureInfo.InvariantCulture))]; corners.Add((new(n[0], n[1], n[2]), new(n[3], n[4], n[5]), new(n[6], n[7]))); }
            else if (w[0] == "face") all.Add([.. w[1..].Select(i => corners[int.Parse(i, CultureInfo.InvariantCulture) - 1])]);
        }
        return all;
    }

    /// <summary>In Blender it is 2 m wide, 4 deep and 1 tall: the file has it lying, and here it stands again.</summary>
    [Fact]
    public void ABox_ComesOutStanding_WithItsColor_AndOneBoxOfCollision()
    {
        var file = new GltfMaker();
        ConvertedModel m = Made(file.Node(file.Box(new(-1, 0, -3), new(1, 1, 1), file.Material("red", "[1,0,0,1]"))));
        Assert.Equal((12, 1, 1), (m.Faces, m.Pieces, m.Boxes));
        Assert.Equal(new Vector3(2, 4, 1), m.Size);
        Assert.Equal([255, 0, 0], Assert.Single(Lines(m, "color")));
        Assert.Equal([-1, -1, 0, 1, 3, 1], Assert.Single(Lines(m, "box")));
        Assert.Null(m.Picture);
        Assert.Empty(m.Notes);
        Assert.Equal(24, Lines(m, "corner").Length);
        foreach ((Vector3 At, Vector3 Normal, Vector2 Uv)[] f in Faces(m))
        {
            Vector3 looks = Vector3.Normalize(Vector3.Cross(f[1].At - f[0].At, f[2].At - f[0].At));
            Assert.True(Vector3.Dot(looks, f[0].At - new Vector3(0, 1, 0.5f)) > 0, "its faces look outside");
            Assert.True(Vector3.Distance(looks, f[0].Normal) < 1e-3f);
        }
        Assert.True(ModelFile.Check(m.Text).Good);
        Assert.Equal(m.Text, Made(file).Text);  // the same file gives the same model
    }

    /// <summary>A mirrored object, one inside of another, turned and with another size: each one where Blender shows it.</summary>
    [Fact]
    public void TheObjects_KeepTheirPlace_AndAMirroredOneIsNotInsideOut()
    {
        var file = new GltfMaker();
        int box = file.Box(new(0, 0, 0), new(1, 1, 1));
        file.Node(box, "mirrored", ",\"scale\":[-1,1,1]").Node(box, "moved", ",\"translation\":[2,0,0],\"rotation\":[0,0.70710678,0,0.70710678],\"scale\":[2,2,2]");
        ConvertedModel m = Made(file);
        Assert.Equal(24, m.Faces);
        Assert.Equal(new Vector3(5, 3, 2), m.Size);
        foreach ((Vector3 At, Vector3 Normal, Vector2 Uv)[] f in Faces(m))
        {
            Vector3 middle = (f[0].At + f[1].At + f[2].At) / 3, centre = middle.X < 1 ? new(-0.5f, -0.5f, 0.5f) : new(3, 1, 1);
            Assert.True(Vector3.Dot(Vector3.Cross(f[1].At - f[0].At, f[2].At - f[0].At), middle - centre) > 0);
        }
        Assert.Equal([231, 231, 231], Assert.Single(Lines(m, "color")));  // the grey of Blender
    }

    [Fact]
    public void AScene_OfManyMaterials_IsOneModelWithOnePicture()
    {
        var image = new PngImage(64, 32, [.. Enumerable.Range(0, 64 * 32).SelectMany(i => i % 64 < 32 ? new byte[] { 200, 10, 10, 255 } : [10, 10, 200, 255])]);
        Vector2[] half = [new(0, 0), new(0.5f, 0), new(0.5f, 1), new(0, 1)], other = [new(7.5f, -3), new(8, -3), new(8, -2), new(7.5f, -2)];
        var file = new GltfMaker();
        file.Node(file.Box(new(0, 0, 0), new(1, 1, 1), file.Material("left", "[1,1,1,1]", image.Write()), half));
        file.Node(file.Box(new(2, 0, 0), new(3, 1, 1), file.Material("right", "[1,1,1,1]", image.Write()), other));
        file.Node(file.Box(new(4, 0, 0), new(5, 1, 1), file.Material("green", "[0,1,0,1]")));
        ConvertedModel m = Made(file);
        Assert.Equal("", ModelFile.WhyPicture(m.Picture));
        Assert.Contains("\npicture thing.png\n", Encoding.UTF8.GetString(m.Text));
        PngImage picture = PngImage.Read(m.Picture)!;
        foreach ((Vector3 At, Vector3 Normal, Vector2 Uv)[] f in Faces(m))
        {
            Vector2 uv = (f[0].Uv + f[1].Uv + f[2].Uv) / 3;
            int at = ((int)(uv.Y * picture.Height) * picture.Width + (int)(uv.X * picture.Width)) * 4;
            int[] seen = [picture.Points[at], picture.Points[at + 1], picture.Points[at + 2]];
            Assert.Equal(f[0].At.X < 1.5f ? [200, 10, 10] : f[0].At.X < 3.5f ? [10, 10, 200] : [0, 255, 0], seen);
        }
    }

    [Fact]
    public void AMaterial_TintsItsPicture()
    {
        var image = new PngImage(16, 16, [.. Enumerable.Repeat(new byte[] { 255, 255, 255, 255 }, 256).SelectMany(p => p)]);
        var file = new GltfMaker();
        ConvertedModel m = Made(file.Node(file.Box(new(0, 0, 0), new(1, 1, 1), file.Material("half", "[0.2158605,1,0,1]", image.Write()), [new(0, 0), new(1, 0), new(1, 1), new(0, 1)])));
        Assert.Equal([128, 255, 0], PngImage.Read(m.Picture)!.Points[..3].Select(b => (int)b));
    }

    /// <summary>A sheet of 60 x 60 squares that go up and down: 7200 faces.</summary>
    private static GltfMaker Sheet(int side)
    {
        var at = new List<Vector3>();
        var order = new List<int>();
        for (int y = 0; y <= side; y++) for (int x = 0; x <= side; x++) at.Add(new(x * 0.1f, MathF.Sin(x * 0.3f) * MathF.Cos(y * 0.2f), y * 0.1f));
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                int n = y * (side + 1) + x;
                order.AddRange([n, n + side + 1, n + 1, n + 1, n + side + 1, n + side + 2]);
            }
        Vector3[] up = [.. at.Select(_ => Vector3.UnitY)];
        var file = new GltfMaker();
        return file.Node(file.Mesh([.. at], [.. order], up));
    }

    [Fact]
    public void ALargeShape_IsCutInPiecesThatFit_WithoutLosingAFace()
    {
        ConvertedModel m = Made(Sheet(60));
        Assert.Equal(7200, m.Faces);
        Assert.True(ModelFile.Check(m.Text).Good);
        Assert.InRange(m.Pieces, 7200 / ModelFile.MostFaces, 7200 / ModelFile.MostFaces * 3 / 2);
        Assert.InRange(m.Boxes, 2, ModelFile.MostBoxes);
        Assert.Equal(7200, Faces(m).Select(f => (f[0].At + f[1].At + f[2].At) / 3).Distinct().Count());
        // All of its surface is inside of some box: nobody falls through it.
        float[][] boxes = Lines(m, "box");
        Assert.All(Faces(m).SelectMany(f => f), c => Assert.Contains(boxes, b => Enumerable.Range(0, 3).All(a => c.At[a] >= b[a] - 0.002f && c.At[a] <= b[a + 3] + 0.002f)));
    }

    /// <summary>Four walls and a roof with the front open: who comes in does not hit anything.</summary>
    [Fact]
    public void AnOpenPlace_KeepsItsInsideFree()
    {
        var file = new GltfMaker();
        file.Node(file.Box(new(-3, 0, -3), new(-2.8f, 3, 3))).Node(file.Box(new(2.8f, 0, -3), new(3, 3, 3))).Node(file.Box(new(-3, 0, -3), new(3, 3, -2.8f))).Node(file.Box(new(-3, 2.8f, -3), new(3, 3, 3)));
        ConvertedModel m = Made(file);
        float[][] boxes = Lines(m, "box");
        Assert.DoesNotContain(boxes, b => b[0] < 0 && b[3] > 0 && b[1] < 0 && b[4] > 0 && b[2] < 1 && b[5] > 1);
        Assert.Contains(boxes, b => b[0] < -2.8f && b[3] < -2);
    }

    [Fact]
    public void AnObjectThatIsOnlyForTheCollision_IsNotDrawn()
    {
        var file = new GltfMaker();
        int small = file.Box(new(0, 0, 0), new(1, 1, 1));
        file.Node(small, "tree").Node(small, "col_trunk", ",\"translation\":[0.25,0,-0.25],\"scale\":[0.5,3,0.5]");
        ConvertedModel m = Made(file);
        Assert.Equal(12, m.Faces);
        Assert.Equal([0.25f, -0.25f, 0, 0.75f, 0.25f, 3], Assert.Single(Lines(m, "box")));
    }

    /// <summary>Its faces are written as they are, without being drawn, and nobody guesses boxes for it. Its name also says it for what hangs from it.</summary>
    [Fact]
    public void AnObjectThatStopsFaceByFace_IsNotDrawnEither()
    {
        var file = new GltfMaker();
        int small = file.Box(new(0, 0, 0), new(1, 1, 1));
        file.Node(small, "ramp").Node(small, "Solid_ramp", ",\"translation\":[0.25,0,-0.25],\"scale\":[0.5,3,0.5]");
        ConvertedModel m = Made(file);
        Assert.Equal((12, 12, 0), (m.Faces, m.Solid, m.Boxes));
        string text = System.Text.Encoding.UTF8.GetString(m.Text);
        string[] hidden = text[text.IndexOf("piece solid\n", StringComparison.Ordinal)..].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1 + 8 + 12, hidden.Length);
        Assert.Contains("corner 0.25 -0.25 0", hidden);
        Assert.Contains("corner 0.75 0.25 3", hidden);
        ModelFile.Found found = ModelFile.Check(m.Text);
        Assert.Equal((true, 12, 12, 0), (found.Good, found.Faces, found.Solid, found.Boxes));
        Assert.Contains("12", Assert.Single(m.Notes));

        // With a box too, both.
        ConvertedModel both = Made(file.Node(small, "col_base"));
        Assert.Equal((12, 1), (both.Solid, both.Boxes));
    }

    /// <summary>Who does not know Blender writes one more word, and what is seen is what is touched.</summary>
    [Fact]
    public void WithTheWordSolid_WhatIsSeenIsWhatIsTouched()
    {
        var file = new GltfMaker();
        int small = file.Box(new(0, 0, 0), new(1, 1, 1));
        ConvertedModel m = ModelConverter.Convert(file.Node(small).Make(), _dir, "ramp", solid: true);
        ModelFile.Found found = ModelFile.Check(m.Text);
        Assert.Equal((true, 12, 12, 0, 1), (found.Good, found.Faces, found.Solid, found.Boxes, found.Pieces));
        Assert.Equal((12, 0), (m.Solid, m.Boxes));

        var many = new GltfMaker();
        int one = many.Box(new(0, 0, 0), new(1, 1, 1));
        for (int i = 0; i < 342; i++) many.Node(one, "b" + i, string.Create(CultureInfo.InvariantCulture, $",\"translation\":[{i % 19 * 2},0,{i / 19 * 2}]"));
        Assert.Equal("too_many_touched", Assert.Throws<ModelException>(() => ModelConverter.Convert(many.Make(), _dir, "many", solid: true)).Key);
        Assert.Equal(0, ModelConverter.Convert(many.Make(), _dir, "many").Solid);
    }

    [Theory]
    [InlineData("C:\\a b\\ramp.glb", "C:\\a b\\ramp.glb", false)]
    [InlineData("\"C:\\a b\\ramp.glb\"", "C:\\a b\\ramp.glb", false)]
    [InlineData("\"C:\\a b\\ramp.glb\" solid", "C:\\a b\\ramp.glb", true)]
    [InlineData(" C:\\a b\\ramp.glb   SOLID ", "C:\\a b\\ramp.glb", true)]
    [InlineData("solid.glb", "solid.glb", false)]
    public void TheWordGoesAfterTheFile(string typed, string file, bool solid) => Assert.Equal((file, solid), ModelConverter.Asked(typed));

    [Fact]
    public void WhatStopsFaceByFace_MovesWithTheRest_AndHasItsLimit()
    {
        var file = new GltfMaker();
        int far = file.Box(new(100, 20, 0), new(102, 21, 2));
        ConvertedModel m = Made(file.Node(far).Node(far, "solid_far"));
        Assert.Contains("piece solid\ncorner ", System.Text.Encoding.UTF8.GetString(m.Text));
        Assert.All(Lines(m, "corner"), c => Assert.InRange(c[0], -1, 1));

        var many = new GltfMaker();
        int one = many.Box(new(0, 0, 0), new(1, 1, 1));
        many.Node(one);
        for (int i = 0; i < 342; i++) many.Node(one, "solid_" + i, string.Create(CultureInfo.InvariantCulture, $",\"translation\":[{i % 19 * 2},0,{i / 19 * 2}]"));
        Assert.Equal("too_many_solid", Assert.Throws<ModelException>(() => Made(many)).Key);
    }

    [Fact]
    public void WhatWasFarFromTheOrigin_IsPutByTheMiddleOfItsBase()
    {
        var file = new GltfMaker();
        ConvertedModel m = Made(file.Node(file.Box(new(100, 20, 0), new(102, 21, 2))));
        Assert.Equal([-1, -1, 0, 1, 1, 1], Assert.Single(Lines(m, "box")));
        Assert.Single(m.Notes);
    }

    [Fact]
    public void WhatCannotBe_IsSaidInWords()
    {
        Assert.Equal("not_gltf", Refused("hello"u8.ToArray()));
        Assert.Equal("old_gltf", Refused([.. "glTF"u8, 1, 0, 0, 0, .. new byte[20]]));
        Assert.Equal("no_file", Assert.Throws<ModelException>(() => ModelConverter.Convert(Path.Combine(_dir, "none.glb"))).Key);
        Assert.Equal("empty", Refused("{\"asset\":{\"version\":\"2.0\"}}"u8.ToArray()));
        Assert.Equal("too_many_pieces", Refused(Sheet(180)));
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0];
        Vector2[] uvs = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];
        var file = new GltfMaker();
        Assert.Equal("not_png", Refused(file.Node(file.Box(default, Vector3.One, file.Material("photo", "[1,1,1,1]", jpeg), uvs))));
        file = new GltfMaker();
        Assert.Equal("bad_png", Refused(file.Node(file.Box(default, Vector3.One, file.Material("half", "[1,1,1,1]", [.. new PngImage(16, 16, new byte[1024]).Write()[..40]]), uvs))));
        file = new GltfMaker();
        Assert.Equal("repeats", Refused(file.Node(file.Box(default, Vector3.One, file.Material("wall", "[1,1,1,1]", new PngImage(16, 16, new byte[1024]).Write()), [new(0, 0), new(9, 0), new(9, 1), new(0, 1)]))));
        file = new GltfMaker();
        Assert.Equal("too_big", Refused(file.Node(file.Box(default, new(200, 1, 1)))));
        file = new GltfMaker();
        Assert.Equal("too_small", Refused(file.Node(file.Box(default, new(0.001f)))));
        file = new GltfMaker { More = ",\"extensionsRequired\":[\"KHR_draco_mesh_compression\"]" };
        Assert.Equal("compressed", Refused(file.Node(file.Box(default, Vector3.One))));
        file = new GltfMaker { More = ",\"extensionsRequired\":[\"ABC_thing\"]" };
        Assert.Equal("needs", Refused(file.Node(file.Box(default, Vector3.One))));
        Assert.Equal("bad_name", Assert.Throws<ModelException>(() => ModelConverter.NameFrom("¿?")).Key);
    }

    /// <summary>A file that is cut or changed anywhere gives a model or says why not: nothing else.</summary>
    [Fact]
    public void ABrokenFile_NeverEndsInAnythingElse()
    {
        var file = new GltfMaker();
        byte[] good = file.Node(file.Box(default, Vector3.One, file.Material("a", "[1,1,1,1]", new PngImage(16, 16, new byte[1024]).Write()), [new(0, 0), new(1, 0), new(1, 1), new(0, 1)])).Make();
        var random = new Random(7);
        int refused = 0;
        for (int i = 0; i < 3000; i++)
        {
            byte[] bad = i % 3 == 0 ? good[..random.Next(good.Length)] : [.. good];
            for (int k = 0; k < 1 + i % 4 && bad.Length > 0; k++) bad[random.Next(bad.Length)] = i % 2 == 0 ? (byte)random.Next(256) : (byte)"0123456789-,[]{}\""[random.Next(17)];
            try { ModelConverter.Convert(bad, _dir, "thing"); }
            catch (ModelException) { refused++; }
        }
        Assert.InRange(refused, 1000, 3000);
        // And one that names a file of somewhere else of the computer does not read it.
        string outside = Encoding.UTF8.GetString(good[20..(20 + BitConverter.ToInt32(good, 12))]).Replace("{\"byteLength\":", "{\"uri\":\"../../secret.bin\",\"byteLength\":");
        Assert.Equal("no_part", Refused(Encoding.UTF8.GetBytes(outside)));
    }

    [Theory]
    [InlineData("Árbol Grande (2)", "arbol_grande_2")]
    [InlineData("2x4", "m2x4")]
    [InlineData("__a--b__", "a_b")]
    public void TheName_IsOneThatScriptsCanWrite(string file, string name) => Assert.Equal(name, ModelConverter.NameFrom(file));

    [Fact]
    public void TheFolder_IsAResourceThatStarts()
    {
        var file = new GltfMaker();
        file.Node(file.Box(default, Vector3.One, file.Material("a", "[1,0,0,1]")));
        ConvertedModel m = Made(file, "Red box");
        string at = OwnModelFolder.Save(_dir, m);
        Assert.EndsWith(Path.Combine("my-models", "models", "red_box.model"), at);
        OwnModelFolder.Save(_dir, m with { Name = "other", Picture = new PngImage(16, 16, new byte[1024]).Write(), Text = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(m.Text).Replace("color 255 0 0", "picture other.png")) });
        Assert.Equal(["other", "red_box"], OwnModelFolder.Names(_dir));
        string home = Path.Combine(_dir, OwnModelFolder.Resource);
        ParsedResourceManifest manifest = ManifestParser.LoadFromFolder(home)!;
        Assert.Empty(manifest.Problems);
        var said = new List<string>();
        string text = Encoding.UTF8.GetString(new ScriptPackages().Build(manifest, home, said.Add)!.Text);
        Assert.Empty(said);
        Assert.Contains("meta scarlett_model models/red_box.model", text);
        Assert.Contains("models/other.png", text);
        Assert.True(OwnModelFolder.Remove(_dir, "other"));
        Assert.False(OwnModelFolder.Remove(_dir, "../my-models/models/red_box"));
        Assert.Equal(["red_box"], OwnModelFolder.Names(_dir));
        Assert.False(File.Exists(Path.Combine(home, "models", "other.png")));
    }

    /// <summary>
    /// Samples/blender-sign.glb was exported by Blender 5.3: a body and a ball of one material, a cone turned upside down of another, a sign with a
    /// picture that is turned thirty degrees, and two boxes that are only for the collision. The ball has a modifier.
    /// </summary>
    [Fact]
    public void WhatBlenderExports_ComesOutAsItWasThere()
    {
        string file = Path.Combine(FunctionStatusTests.Repo(), "tests", "ScarlettServer.Tests", "Samples", "blender-sign.glb");
        ConvertedModel m = ModelConverter.Convert(file);
        Assert.Equal("blender_sign", m.Name);
        Assert.NotNull(m.Picture);
        Assert.InRange(m.Size.Z, 3.85f, 3.9f);
        Assert.Equal(2, m.Boxes);
        float[][] boxes = Lines(m, "box");
        Assert.Contains(boxes, b => b.Zip([-0.25f, -0.25f, 0, 0.25f, 0.25f, 2.4f]).All(v => Math.Abs(v.First - v.Second) < 0.001f));
        Assert.Contains(boxes, b => b.Zip([-0.65f, -0.4f, 2.5f, 0.65f, 0.4f, 3.3f]).All(v => Math.Abs(v.First - v.Second) < 0.001f));
        var faces = Faces(m);
        Assert.Equal(m.Faces, faces.Count);
        // Every surface looks to the outside of its own part, and its corners go round against the clock.
        Assert.All(faces, f => Assert.True(Vector3.Dot(Vector3.Cross(f[1].At - f[0].At, f[2].At - f[0].At), f[0].Normal) > 0));
        // The cone has its point on the ground, and the front of the sign looks where it was turned to.
        Assert.Contains(faces, f => f.Any(c => c.At.Length() < 0.001f));
        var front = new Vector3(0.5f, -0.866f, 0);
        Assert.Equal(2, faces.Count(f => f.All(c => Vector3.Dot(c.Normal, front) > 0.999f && c.At.Z is > 2.49f and < 3.31f && Math.Abs(Vector3.Dot(c.At, front) - 0.05f) < 0.001f)));
    }

    /// <summary>With people inside: one order, and each one of them has it. They do not get the file of Blender.</summary>
    [Fact]
    public async Task OneOrder_AndThePlayersHaveIt()
    {
        var file = new GltfMaker();
        string scene = Path.Combine(_dir, "Mi señal.glb");
        File.WriteAllBytes(scene, file.Node(file.Box(default, Vector3.One, file.Material("a", "[1,1,1,1]", new PngImage(16, 16, new byte[1024]).Write()), [new(0, 0), new(1, 0), new(1, 1), new(0, 1)])).Make());
        var log = new List<string>();
        async Task Say(string text)
        {
            for (int i = 0; i < 400; i++) { lock (log) if (log.Any(l => l.Contains(text))) return; await Task.Delay(15); }
            lock (log) Assert.Fail($"'{text}' was not said:\n{string.Join("\n", log)}");
        }
        await using var srv = new UdpTestServer(c => c.BaseResources = "", prepare: host => host.Log += line => { lock (log) log.Add(line); });
        void Do(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config), line);
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        Do($"/model add \"{scene}\" solid");
        await a.Until(() => a.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == OwnModelFolder.Resource), "the model does not reach the player");
        ScriptMessage start = a.Of(ScriptMessageKind.ResourceStart).Last(m => m.Name == OwnModelFolder.Resource);
        Dictionary<string, string> files = await a.DownloadAsync(start.Data);
        Assert.Equal(["*", "models/mi_senal.model", "models/mi_senal.png"], files.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("meta scarlett_model models/mi_senal.model", files["*"]);
        Assert.Contains("\nsolid\n", files["models/mi_senal.model"]);
        Do("/model list");
        await Say("mi_senal");
        Do("/model add nothing.glb");
        await Say("/model add: ");
        Do("/model remove mi_senal");
        for (int i = 0; i < 200 && OwnModelFolder.Names(srv.Host.Resources.DirectoryPath).Count > 0; i++) await Task.Delay(15);
        Assert.Empty(OwnModelFolder.Names(srv.Host.Resources.DirectoryPath));
    }
}
