using System.IO;
using System.Net;
using System.Text.Json;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The files of a server from outside: what can be done with them, and that nothing goes out of their folder.</summary>
public sealed class ServerFilesTests
{
    private static string[] Names(JsonElement answer) => [.. answer.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("name").GetString()!)];

    [Fact]
    public async Task AFile_IsWritten_Read_Renamed_AndDeleted()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        Assert.Equal(["resources", "logs", "server.cfg"], Names(await admin.Get("files")));
        await admin.Post("files/folder", new { path = "resources/notes" });
        string first = (await admin.Post("files/text", new { path = "resources/notes/a.lua", text = "print('ñandú')", version = "" })).GetProperty("version").GetString()!;
        JsonElement read = await admin.Get("files/text?path=resources/notes/a.lua");
        Assert.Equal(("print('ñandú')", first), (read.GetProperty("text").GetString(), read.GetProperty("version").GetString()));

        // Two people with the same file open.
        await admin.Post("files/text", new { path = "resources/notes/a.lua", text = "print(2)", version = first });
        await admin.Refused(HttpStatusCode.Conflict, "files/text", new { path = "resources/notes/a.lua", text = "print(3)", version = first });
        await admin.Post("files/rename", new { path = "resources/notes/a.lua", to = "resources/notes/in/b.lua" });
        await admin.Refused(HttpStatusCode.Conflict, "files/rename", new { path = "resources/notes/in/b.lua", to = "resources/notes/in" });
        Assert.Equal(["in"], Names(await admin.Get("files?path=resources/notes")));
        await admin.Post("files/delete", new { path = "resources/notes" });
        Assert.Equal(HttpStatusCode.NotFound, (await admin.TryGet("files?path=resources/notes")).Code);

        string dir = srv.Host.BaseDirectory;
        File.WriteAllBytes(Path.Combine(dir, "resources", "old.lua"), [0x2D, 0x2D, 0xF1]);  // of before UTF-8
        Assert.Equal("--ñ", (await admin.Get("files/text?path=resources/old.lua")).GetProperty("text").GetString());
        File.WriteAllBytes(Path.Combine(dir, "resources", "photo.png"), [1, 0, 2]);
        Assert.True((await admin.Get("files/text?path=resources/photo.png")).GetProperty("binary").GetBoolean());
        Assert.Equal([1, 0, 2], await admin.Bytes("files/download?path=resources/photo.png"));
        Assert.Equal("", (await admin.Get("files/text?path=server.cfg")).GetProperty("text").GetString());
    }

    [Theory]
    [InlineData("server-config.json")]
    [InlineData("data/players.json")]
    [InlineData("backups/a.zip")]
    [InlineData("server-mods/a.asi")]
    [InlineData("../other/a")]
    [InlineData("resources/../server-config.json")]
    [InlineData("resources/../../x")]
    [InlineData("resources\\..\\server-config.json")]
    [InlineData("/etc/passwd")]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("resources/a:stream")]
    [InlineData("resources/con.lua")]
    [InlineData("resources/a./b")]
    [InlineData("resources")]
    [InlineData("logs/audit.log")]
    [InlineData("server.cfg/a")]
    [InlineData("")]
    public async Task NoOtherPlace_IsWritten(string path)
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        string config = File.ReadAllText(srv.Host.ConfigFilePath!);
        foreach ((string order, object body) in new (string, object)[] { ("files/text", new { path, text = "x" }), ("files/delete", new { path }), ("files/folder", new { path }), ("files/rename", new { path, to = "resources/z" }), ("files/rename", new { path = "resources/z", to = path }) })
        {
            if (path == "server.cfg" && order == "files/text") continue;
            HttpStatusCode code = (await admin.TryPost(order, body)).Code;
            Assert.True(code is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Conflict, $"{order} {path}: {code}");
        }
        Assert.NotEqual(HttpStatusCode.OK, (await admin.TrySend($"files/upload?path={Uri.EscapeDataString(path)}&name=../../x", [1])).Code);
        if (!path.StartsWith("logs") && path is not ("" or "resources")) Assert.NotEqual(HttpStatusCode.OK, (await admin.TryGet($"files/text?path={Uri.EscapeDataString(path)}")).Code);
        Assert.Equal(config, File.ReadAllText(srv.Host.ConfigFilePath!));
        Assert.True(Directory.Exists(Path.Combine(srv.Host.BaseDirectory, "resources")));
    }

    [Fact]
    public async Task AZip_IsUnpacked_OnlyInItsPlace()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        byte[] one = FakeHub.Zip(("fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta6'"), ("html/a.html", "a"), (".git/config", "x"), ("__MACOSX/a", "x"));
        Assert.Equal("my-map", (await admin.Send("files/upload?path=resources&name=my-map.zip&unpack=1", one)).GetProperty("put")[0].GetString());
        Assert.Equal(["html", "fxmanifest.lua"], Names(await admin.Get("files?path=resources/my-map")));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.TrySend("files/upload?path=resources&name=my-map.zip&unpack=1", one)).Code);
        await admin.Send("files/upload?path=resources&name=my-map.zip&unpack=1&replace=1", one);
        await TestUntil(() => srv.Host.Resources.IsRunning("my-map"));

        await admin.Send("files/upload?path=resources&name=several.zip&unpack=1", FakeHub.Zip(("a/fxmanifest.lua", "fx_version 'cerulean'"), ("b/fxmanifest.lua", "fx_version 'cerulean'")));
        Assert.Subset(Names(await admin.Get("files?path=resources")).ToHashSet(), new HashSet<string> { "a", "b", "my-map" });
        foreach (string evil in new[] { "../out.lua", "a/../../out.lua", "C:/out.lua", "a/con" })
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.TrySend("files/upload?path=resources&name=x.zip&unpack=1", FakeHub.Zip((evil, "x")))).Code);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.TrySend("files/upload?path=resources&name=x.zip&unpack=1", [1, 2, 3])).Code);
        Assert.Empty(Directory.EnumerateFiles(srv.Host.BaseDirectory, "out.lua", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(srv.Host.BaseDirectory, ".uploads")));

        await admin.Send("files/upload?path=resources/my-map&name=b.bin", [0, 1]);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.TrySend("files/upload?path=resources/my-map&name=b.bin", [0, 1])).Code);
        using var back = new System.IO.Compression.ZipArchive(new MemoryStream(await admin.Bytes("files/download?path=resources/my-map")));
        Assert.Contains(back.Entries, e => e.FullName == "html/a.html");
    }

    private static Task TestUntil(Func<bool> ready) => UdpTestServer.WaitUntil(ready);

    [Fact]
    public async Task ALink_IsNotFollowed()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        try { Directory.CreateSymbolicLink(Path.Combine(srv.Host.BaseDirectory, "resources", "way"), Path.Combine(srv.Host.BaseDirectory, "data")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }  // Windows asks for a right for it
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.TryGet("files?path=resources/way")).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.TryPost("files/text", new { path = "resources/way/a.txt", text = "x" })).Code);
        Assert.DoesNotContain("way", Names(await admin.Get("files?path=resources")));
        Directory.Delete(Path.Combine(srv.Host.BaseDirectory, "resources", "way"));
    }

    [Fact]
    public async Task AResourceThatIsDeleted_StopsFirst()
    {
        await using UdpTestServer srv = AdminClient.Server();
        var admin = new AdminClient(srv.Http);
        await admin.Post("resources/new", new { kind = "empty", name = "notes" });
        Assert.True(srv.Host.Resources.IsRunning("notes"));
        await admin.Post("files/delete", new { path = "resources/notes" });
        Assert.Null(srv.Host.Resources.Find("notes"));
    }
}
