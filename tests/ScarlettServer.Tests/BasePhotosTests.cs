using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The resource "photos", that answers in the place of screenshot-basic: a photo in pieces, and only the one that was asked for.</summary>
public sealed class BasePhotosTests
{
    private static long[] Asked(ScriptClient c) => [.. c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "photos:ask").Select(m => { var a = new MpReader(m.Data); a.ReadArrayHeader(); return a.ReadInt(); })];
    private static MpWriter Piece(long ticket, int index, int count, string data) => new MpWriter().Array(4).Int(ticket).Int(index).Int(count).Text(data);

    [Fact]
    public async Task OnlyThePhotoThatWasAskedFor_Arrives()
    {
        var log = new List<string>();
        await using var server = new UdpTestServer(c => c.EntityAuthority = "vehicles", host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            string from = Path.Combine(OfficialScript.Repo, "src", "ScarlettServer.Core", "BaseResources", "photos"), to = Path.Combine(host.Resources.DirectoryPath, "photos"), phone = Path.Combine(host.Resources.DirectoryPath, "cam");
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
            Directory.CreateDirectory(phone);
            File.WriteAllText(Path.Combine(phone, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\ndependency 'screenshot-basic'\nserver_script 'server.lua'\n");
            File.WriteAllText(Path.Combine(phone, "server.lua"), """
                RegisterNetEvent('cam:take', function(what)
                    exports['screenshot-basic']:requestClientScreenshot(source, { encoding = 'png' }, function(err, data)
                        print('photo', what, err, data and #data, data and data:sub(1, 27))
                    end)
                end)
                """);
        });
        ScriptClient a = await ScriptClient.EnterAsync(server, "a", "Ana", x: 0), b = await ScriptClient.EnterAsync(server, "b", "Bea", x: 5);
        async Task<long> Ask(string what, int nth)
        {
            a.Emit("cam:take", new MpWriter().Array(1).Text(what));
            await a.Until(() => Asked(a).Length == nth, what + " is not asked for");
            return Asked(a)[nth - 1];
        }
        Task Says(string what) => a.Until(() => { lock (log) return log.Any(l => l.Replace('\t', ' ').Contains(what)); }, "nobody says: " + what);

        long ticket = await Ask("good", 1);
        string one = "data:image/jpeg;base64,/9j/" + new string('A', 29973), two = new string('B', 500) + "==";
        b.Emit("photos:piece", Piece(ticket, 1, 1, "data:image/jpeg;base64,/9j/AAAA"));  // of somebody else: as if nothing
        a.Emit("photos:piece", Piece(ticket, 1, 2, one));
        a.Emit("photos:piece", Piece(ticket, 2, 2, two));
        await Says("photo good false 30502 data:image/jpeg;base64,/9j/");

        a.Emit("photos:piece", Piece(await Ask("page", 2), 1, 1, "data:text/html;base64,PGI+"));
        await Says("photo page it is not a photo nil nil");
        a.Emit("photos:piece", Piece(await Ask("order", 3), 2, 2, two));
        await Says("photo order it came broken nil nil");
        a.Emit("photos:piece", Piece(await Ask("off", 4), 0, 0, "the player has the photos off"));
        await Says("photo off the game of the player says: the player has the photos off nil nil");
        await Ask("gone", 5);
        a.Emit("cam:take", new MpWriter().Array(1).Text("twice"));
        await Says("photo twice there is already one of that player on its way nil nil");
    }
}
