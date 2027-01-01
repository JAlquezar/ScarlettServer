using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>WebSockets that a resource opens, in Lua and in JavaScript, with a real one at the other side.</summary>
public sealed class ScriptSocketTests
{
    /// <summary>Says hello, gives back what it hears in capitals, and closes when it hears "bye".</summary>
    private sealed class Echo : IDisposable
    {
        private readonly HttpListener _listener = new();
        public readonly int Port = UdpTestServer.FreePort(tcp: true);
        public readonly List<string> Heard = [];
        public int Gone;

        public Echo()
        {
            _listener.Prefixes.Add($"http://localhost:{Port}/");
            _listener.Start();
            _ = Task.Run(async () =>
            {
                try { while (true) _ = TalkAsync(await _listener.GetContextAsync()); }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException) { /* the test ended */ }
            });
        }

        private async Task TalkAsync(HttpListenerContext c)
        {
            string key = c.Request.Headers["X-Key"] ?? "none", wanted = c.Request.Headers["Sec-WebSocket-Protocol"] ?? "";
            WebSocket ws = (await c.AcceptWebSocketAsync(wanted.Length > 0 ? wanted.Split(',')[0] : null)).WebSocket;
            try
            {
                await ws.SendAsync(Encoding.UTF8.GetBytes("hello " + key), WebSocketMessageType.Text, true, default);
                byte[] piece = new byte[65536];
                while (true)
                {
                    WebSocketReceiveResult r = await ws.ReceiveAsync(piece, default);
                    if (r.MessageType == WebSocketMessageType.Close) { lock (Heard) Heard.Add($"close {(int?)r.CloseStatus} {r.CloseStatusDescription}"); await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", default); break; }
                    string text = Encoding.UTF8.GetString(piece, 0, r.Count);
                    lock (Heard) Heard.Add(text);
                    if (text == "bye") { await ws.CloseAsync((WebSocketCloseStatus)4001, "as you wish", default); break; }
                    await ws.SendAsync(Encoding.UTF8.GetBytes(text.ToUpperInvariant()), r.MessageType, true, default);
                }
            }
            catch (WebSocketException) { /* cut */ }
            finally { Interlocked.Increment(ref Gone); ws.Dispose(); }
        }

        public void Dispose() => _listener.Close();
    }

    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'\n";

    [Fact]
    public async Task AResource_TalksThroughALineThatStaysOpen_AndItsEndClosesIt()
    {
        using var echo = new Echo();
        string url = $"ws://localhost:{echo.Port}/";
        await using var s = new CoreBench("", c => c.WebAllow = $"localhost:{echo.Port}",
            ("talk/fxmanifest.lua", Manifest), ("talk/s.lua", $$"""
                local line = ConnectWebSocket('{{url}}', {
                    headers = { ['X-Key'] = '42' }, protocols = { 'chat' },
                    open = function(ws) print('open', ws.state, ws.protocol) ws:send('one') ws.send({ two = 2 }) end,
                    message = function(ws, text, binary) print('got', text, binary) if text:find('TWO') then ws:send('bye') end end,
                    close = function(ws, code, why) print('closed', ws.state, code, why, ws:send('late')) end,
                })
                print('first', line.state)
                print('bad', pcall(ConnectWebSocket, '{{url}}', { headers = { ['a b'] = 'c' } }))
                ConnectWebSocket('http://localhost/', { close = function(_, code, why) print('refused', code, why) end })
                """),
            ("stays/fxmanifest.lua", Manifest), ("stays/s.lua", $"ConnectWebSocket('{url}', {{ message = function(_, text) print('stays', text) end }})"),
            ("js/fxmanifest.lua", Manifest.Replace("s.lua", "s.js")), ("js/s.js", $$"""
                const WS = require('ws'), ws = new WS('{{url}}', { headers: { 'X-Key': 'js' } });
                ws.on('open', () => { console.log('js open', ws.readyState === WebSocket.OPEN); ws.send('hi'); });
                ws.onmessage = (e) => { console.log('js got', e.data); if (e.data === 'HI') ws.close(4000, 'done'); };
                ws.addEventListener('close', (e) => console.log('js closed', e.code, ws.readyState, e.wasClean));
                """));
        string All() => string.Join("\n", s.Log);
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("closed\t")) && s.Log.Any(l => l.Contains("js closed")) && s.Log.Any(l => l.Contains("stays\thello none")), 8000), All());
        foreach (string said in new[] { "first\tconnecting", "open\topen\tchat", "got\thello 42\tfalse", "got\tONE\tfalse", "got\t{\"TWO\":2}\tfalse", "closed\tclosed\t4001\tas you wish\tfalse", "bad\tfalse", "refused\t1006\tthe address must begin with ws://", "js open true", "js got hello js", "js got HI", "js closed 1000 3 true" })
            Assert.True(s.Log.Any(l => l.Contains(said)), $"'{said}' was not said:\n{All()}");
        lock (echo.Heard) Assert.Contains("close 4000 done", echo.Heard);

        int before = Volatile.Read(ref echo.Gone);
        s.Do("/resource stop stays");
        Assert.True(await s.Until(() => Volatile.Read(ref echo.Gone) > before), "the line stayed open after its resource");
    }

    [Fact]
    public async Task ALine_OnlyGoesWhereTheOwnerLets_AndWebOffClosesIt()
    {
        using var echo = new Echo();
        string code = $"RegisterCommand('dial', function() ConnectWebSocket('ws://localhost:{echo.Port}/', {{ message = function(ws, t) print('got', t) ws:send('again') end, close = function(_, n, why) print('closed', n, why) end }}) end)";
        await using var s = new CoreBench("", null, ("talk/fxmanifest.lua", Manifest), ("talk/s.lua", code));
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("[script:talk] started"))), string.Join("\n", s.Log));
        s.Do("/dial");
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("closed\t1006\tlocalhost:") && l.Contains("did not allow it")) && s.Log.Any(l => l.Contains("If you trust it: /web allow localhost:"))), string.Join("\n", s.Log));
        Assert.Empty(echo.Heard);

        s.Do($"/web allow localhost:{echo.Port}");
        s.Do("/dial");
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("got\tAGAIN"))), string.Join("\n", s.Log));
        s.Do("/web off");
        Assert.True(await s.Until(() => s.Log.Any(l => l.Contains("closed\t1006\tthe owner of the server turned"))), string.Join("\n", s.Log));
    }
}
