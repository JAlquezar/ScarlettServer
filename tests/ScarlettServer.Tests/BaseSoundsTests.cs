using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The resource "sounds", that answers in the place of xsound and interact-sound: what the server lets through.</summary>
public sealed class BaseSoundsTests
{
    private static string[] Of(ScriptClient c, string name) => [.. c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == name).Select(m => Words(m.Data))];

    /// <summary>A place is written "at".</summary>
    private static string Words(byte[] data)
    {
        var a = new MpReader(data);
        var words = new List<string>();
        for (int left = a.ReadArrayHeader(); left > 0; left--)
        {
            byte[] raw = a.ReadRaw().ToArray();
            var one = new MpReader(raw);
            words.Add(raw[0] is 0xC7 or 0xD8 ? "at" : one.ReadAsText());
        }
        return string.Join('|', words);
    }

    [Fact]
    public async Task AScriptOfTheServer_IsObeyed_AndAPlayerOnlyNear()
    {
        var log = new List<string>();
        await using var server = new UdpTestServer(c => c.EntityAuthority = "vehicles", host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            string from = Path.Combine(OfficialScript.Repo, "src", "ScarlettServer.Core", "BaseResources", "sounds"), to = Path.Combine(host.Resources.DirectoryPath, "sounds"), bar = Path.Combine(host.Resources.DirectoryPath, "bar");
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
            Directory.CreateDirectory(bar);
            File.WriteAllText(Path.Combine(bar, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\ndependency 'xsound'\nserver_script 'server.lua'\n");
            File.WriteAllText(Path.Combine(bar, "server.lua"), """
                RegisterNetEvent('bar:music', function()
                    exports.xsound:PlayUrlPos(source, 'bar', './sounds/song.ogg', 0.4, vector3(1.0, 2.0, 3.0), true)
                    TriggerEvent('InteractSound_SV:PlayOnAll', 'bell', 0.5)
                end)
                """);
        });
        ScriptClient a = await ScriptClient.EnterAsync(server, "a", "Ana", x: 0), b = await ScriptClient.EnterAsync(server, "b", "Bea", x: 5);
        a.Emit("bar:music", new MpWriter().Array(0));
        await a.Until(() => Of(a, "sounds:do").Length == 1, "the music does not come");
        Assert.StartsWith("PlayUrlPos|bar|./sounds/song.ogg|0.4|at|", Of(a, "sounds:do")[0]);
        await b.Until(() => Of(b, "InteractSound_CL:PlayOnAll").SequenceEqual(["bell|0.5"]), "a script of the server is not obeyed");
        Assert.Empty(Of(b, "sounds:do"));

        // From the game of a player: near, not so far, and not without stopping.
        for (int i = 0; i < 20; i++) a.Emit("InteractSound_SV:PlayWithinDistance", new MpWriter().Array(3).Number(5000).Text("lock").Number(0.3));
        a.Emit("InteractSound_SV:PlayWithinDistance", new MpWriter().Array(3).Number(double.NaN).Text("lock").Number(0.3));
        a.Emit("InteractSound_SV:PlayOnAll", new MpWriter().Array(2).Text("noise").Number(1));
        a.Emit("InteractSound_SV:PlayOnOne", new MpWriter().Array(3).Int(2).Text("noise").Number(1));
        await a.Until(() => { lock (log) return log.Any(l => l.Contains("InteractSound_SV:PlayOnOne: Ana asked for it")); }, "nobody is told");
        await b.Until(() => Of(b, "InteractSound_CL:PlayWithinDistance").Length > 0, "the one that is near does not hear it");
        await b.Quiet(200);
        Assert.InRange(Of(b, "InteractSound_CL:PlayWithinDistance").Length, 1, 3);
        Assert.Equal("at|50|lock|0.3", Of(b, "InteractSound_CL:PlayWithinDistance")[0].Replace("50.0", "50"));
        Assert.Single(Of(b, "InteractSound_CL:PlayOnAll"));
        Assert.Empty(Of(b, "InteractSound_CL:PlayOnOne"));
    }
}
