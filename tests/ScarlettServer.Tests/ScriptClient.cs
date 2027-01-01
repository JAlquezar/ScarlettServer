using System.Net.Http;
using System.Text;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A player whose game runs scripts, as the server sees it.</summary>
internal sealed class ScriptClient(UdpTestServer server, Snet2UdpClient udp, bool answers = true)
{
    private readonly Snet2ScriptWire.Assembler _parts = new(1 << 20);
    public readonly List<Snet2ScriptHello> Hellos = [];
    public readonly List<ScriptMessage> Got = [];
    private readonly Snet2ScriptWire.Assembler _screenParts = new(1 << 16);
    /// <summary>The loading screens that the server announced, also to a client that does not run scripts.</summary>
    public readonly List<Snet2LoadScreen> Screens = [];
    /// <summary>What else the player does, for example with the entities.</summary>
    public Action<Snet2Tlv>? Other { get; set; }
    public Func<List<(Snet2Tlv Tlv, bool Reliable)>>? Extra { get; set; }
    public Snet2UdpClient Udp => udp;
    public int Number => Hellos[^1].Player;

    /// <param name="game">Its entities, if it has any: what the server says of them from the first moment.</param>
    public static async Task<ScriptClient> EnterAsync(UdpTestServer server, string id, string name, bool answers = true, double x = 0, EntityClient? game = null)
    {
        var c = new ScriptClient(server, await server.EnterAsync(id, name, x), answers);
        if (game is not null)
        {
            c.Other = t => game.OnMessage(t, Environment.TickCount64);
            c.Extra = () => game.Step(Environment.TickCount64);
        }
        if (answers) await c.Until(() => c.Got.Any(m => m.Kind == ScriptMessageKind.Begin), "the channel did not open");
        return c;
    }

    public async Task Pump()
    {
        while (udp.Inbox.TryRead(out Snet2Tlv t))
        {
            if (t.Tag == (byte)Snet2Tag.ScriptPart && _parts.Add(t.Payload) is { } whole)
            {
                Assert.True(Snet2ScriptWire.TryDecode(whole, out ScriptMessage m));
                Got.Add(m);
            }
            if (t.Tag == (byte)Snet2Tag.LoadScreen && _screenParts.Add(t.Payload) is { } screen)
            {
                Assert.True(Snet2LoadScreenWire.TryDecode(screen, out Snet2LoadScreen? s));
                Screens.Add(s!);
            }
            Other?.Invoke(t);
            if (t.Tag != (byte)Snet2Tag.ScriptHello) continue;
            Assert.True(Snet2ScriptWire.TryDecodeHello(t.Payload, out Snet2ScriptHello hello));
            Hellos.Add(hello);
            if (!answers || !hello.On) continue;
            await udp.SendAsync([(new Snet2Tlv((byte)Snet2Tag.ScriptHello, Snet2ScriptWire.EncodeHello(hello with { Player = 0 })), true)]);
            Send(new ScriptMessage(ScriptMessageKind.Begin, Number: hello.Generation));
        }
        await udp.SendAsync(Extra?.Invoke() ?? []);
    }

    public void Send(ScriptMessage message) => udp.QueueScript(message);
    public void Emit(string name, MpWriter args) => Send(new ScriptMessage(ScriptMessageKind.ClientEvent, name) { Data = args.ToArray() });

    public async Task Until(Func<bool> condition, string why, int timeoutMs = 4000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            await Pump();
            if (condition()) return;
            Assert.True(Environment.TickCount64 < end, $"{why}. Got: {string.Join(", ", Got.Select(m => $"{m.Kind}:{m.Name}"))}");
            await Task.Delay(15);
        }
    }

    public async Task Quiet(int ms = 300) { long end = Environment.TickCount64 + ms; while (Environment.TickCount64 < end) { await Pump(); await Task.Delay(15); } }
    public IEnumerable<ScriptMessage> Of(ScriptMessageKind kind) => Got.Where(m => m.Kind == kind);
    public string? State(string bag, string key) => Of(ScriptMessageKind.BagSet).LastOrDefault(m => m.Name == bag && m.Key == key) is { } m ? Show(m.Data) : null;
    public static string Show(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

    /// <summary>What the game does: asks for the package by its digest, checks it, and then each file.</summary>
    public async Task<Dictionary<string, string>> DownloadAsync(byte[] digest)
    {
        string text = Encoding.UTF8.GetString(await FetchAsync(Convert.ToHexString(digest).ToLowerInvariant()));
        var files = new Dictionary<string, string> { ["*"] = text };
        foreach (string[] line in text.Split('\n').Select(l => l.Split(' ', 4)).Where(l => l[0] is "script" or "file"))
            files[line[3]] = Encoding.UTF8.GetString(await FetchAsync(line[1]));
        return files;
    }

    private async Task<byte[]> FetchAsync(string sha)
    {
        using HttpResponseMessage res = await server.Http.GetAsync("/api/resources/blob/" + sha);
        res.EnsureSuccessStatusCode();
        byte[] data = await res.Content.ReadAsByteArrayAsync();
        Assert.Equal(sha, ScriptPackages.Sha(data));
        return data;
    }
}
