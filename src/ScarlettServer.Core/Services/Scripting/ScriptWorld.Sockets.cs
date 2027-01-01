using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// WebSockets that a resource opens, for the services that tell things by themselves. They go where <see cref="WebGate"/> lets, as the
/// requests do. What happens in one comes back to its machine as "#socket", and the next message is not read until the scripts have that one.
/// </summary>
public sealed partial class ScriptWorld
{
    private const int MaxSockets = 16, MaxSocketBytes = 1 << 20, MaxSocketWaiting = 256;

    private sealed class Line(uint owner, long ticket) : IDisposable
    {
        public readonly uint Owner = owner;
        public readonly long Ticket = ticket;
        public readonly ClientWebSocket Socket = new();
        public readonly CancellationTokenSource Over = new();
        public readonly Channel<(byte[] Data, bool Binary)> Out = Channel.CreateBounded<(byte[], bool)>(new BoundedChannelOptions(MaxSocketWaiting) { SingleReader = true });
        /// <summary>What the script said when it closed it.</summary>
        public (int Code, string Why) Bye = (1000, "");
        public void Dispose() { Socket.Dispose(); Over.Dispose(); }
    }

    private readonly Dictionary<(uint Owner, long Ticket), Line> _lines = [];

    private void DefineSockets()
    {
        Define("ScarlettOpenSocket", (ResourceVm vm, ref MpReader a) =>
        {
            (long ticket, string url) = (a.ReadInt(), a.ReadString());
            List<(string Name, string Value)> headers = ReadHeaders(ref a);
            var protocols = new List<string>();
            if (a.NextIsArray) for (int n = a.ReadArrayHeader(); n > 0; n--) protocols.Add(a.ReadAsText());
            uint owner = vm.Instance;
            string? no = !_s.Web() ? "the owner of the server turned the web of the resources off: /web on"
                : _lines.Keys.Count(k => k.Owner == owner) >= MaxSockets ? $"{MaxSockets} are already open"
                : !Uri.TryCreate(url, UriKind.Absolute, out Uri? address) || address.Scheme is not ("ws" or "wss") ? "the address must begin with ws:// or wss://" : null;
            if (no is not null) { Post(() => TellSocket(owner, ticket, "close", 1006, no)); return Nothing; }
            var line = new Line(owner, ticket);
            try
            {
                foreach ((string name, string value) in headers) line.Socket.Options.SetRequestHeader(name, value);
                foreach (string p in protocols) line.Socket.Options.AddSubProtocol(p);
            }
            catch (ArgumentException ex) { line.Dispose(); throw new ScriptCallException(ex.Message); }
            _lines[(owner, ticket)] = line;
            _ = TalkAsync(line, new Uri(url));
            return Nothing;
        });
        Define("ScarlettSendSocket", (ResourceVm vm, ref MpReader a) =>
        {
            long ticket = a.ReadInt();
            byte[] data = a.ReadBytes().ToArray();
            bool binary = a.ReadTruth();
            if (data.Length > MaxSocketBytes) throw new ScriptCallException($"a message may have up to {MaxSocketBytes >> 20} MB");
            return MpWriter.One(_lines.TryGetValue((vm.Instance, ticket), out Line? line) && line.Out.Writer.TryWrite((data, binary)));
        });
        Define("ScarlettCloseSocket", (ResourceVm vm, ref MpReader a) =>
        {
            if (!_lines.TryGetValue((vm.Instance, a.ReadInt()), out Line? line)) return Nothing;
            int code = a.End || a.NextIsNil ? 1000 : (int)a.ReadNumber();
            if (a is { End: false, NextIsNil: true }) a.ReadRaw();
            string why = a.End || a.NextIsNil ? "" : a.ReadString();
            line.Bye = (code is 1000 or (>= 3000 and < 5000) ? code : 1000, Encoding.UTF8.GetByteCount(why) <= 120 ? why : "");
            line.Out.Writer.TryComplete();
            return Nothing;
        });
    }

    private async Task TalkAsync(Line line, Uri to)
    {
        (int code, string why) = (1006, "");
        string? closed = null;
        try
        {
            using (var patience = CancellationTokenSource.CreateLinkedTokenSource(line.Over.Token))
            {
                patience.CancelAfter(TimeSpan.FromSeconds(WebSeconds));
                await line.Socket.ConnectAsync(to, _outside.Client(follow: false), patience.Token);
            }
            await Ask(() => TellSocket(line.Owner, line.Ticket, "open", 0, line.Socket.SubProtocol ?? ""));
            Task writes = WriteAsync(line);
            (code, why) = await ReadSocketAsync(line);
            line.Out.Writer.TryComplete();
            await writes;
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or InvalidOperationException or System.IO.IOException or System.Net.Http.HttpRequestException)
        {
            for (Exception? e = ex; e is not null; e = e.InnerException) closed ??= (e as WebPlaceException)?.Place;
            why = closed is not null ? $"{closed} is inside the network of the server, and its owner did not allow it: /web allow {closed}" : line.Over.IsCancellationRequested ? "" : ex.Message;
        }
        finally
        {
            Post(() =>
            {
                _lines.Remove((line.Owner, line.Ticket));
                if (closed is not null) SayPlace(line.Owner, closed);
                TellSocket(line.Owner, line.Ticket, "close", code, why);
                line.Dispose();
            });
        }
    }

    private static async Task WriteAsync(Line line)
    {
        try
        {
            await foreach ((byte[] data, bool binary) in line.Out.Reader.ReadAllAsync(line.Over.Token))
                await line.Socket.SendAsync(data, binary ? WebSocketMessageType.Binary : WebSocketMessageType.Text, true, line.Over.Token);
            if (line.Socket.State is WebSocketState.Open or WebSocketState.CloseReceived) await line.Socket.CloseOutputAsync((WebSocketCloseStatus)line.Bye.Code, line.Bye.Why, line.Over.Token);
            line.Over.CancelAfter(TimeSpan.FromSeconds(5));  // for the other side to say goodbye too
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or InvalidOperationException or System.IO.IOException) { line.Over.Cancel(); }
    }

    private async Task<(int Code, string Why)> ReadSocketAsync(Line line)
    {
        byte[] piece = new byte[16 << 10];
        using var whole = new System.IO.MemoryStream();
        while (true)
        {
            WebSocketReceiveResult r;
            try { r = await line.Socket.ReceiveAsync(piece, line.Over.Token); }
            catch (OperationCanceledException) when (line.Out.Reader.Completion.IsCompleted) { return line.Bye; }
            if (r.MessageType == WebSocketMessageType.Close) return ((int?)r.CloseStatus ?? 1005, r.CloseStatusDescription ?? "");
            whole.Write(piece, 0, r.Count);
            if (whole.Length > MaxSocketBytes) { line.Over.Cancel(); return (1009, $"a message with more than {MaxSocketBytes >> 20} MB"); }
            if (!r.EndOfMessage) continue;
            byte[] data = whole.ToArray();
            whole.SetLength(0);
            bool binary = r.MessageType == WebSocketMessageType.Binary;
            if (!await Ask(() => { if (!_s.Web()) return false; TellSocket(line.Owner, line.Ticket, "message", binary ? 1 : 0, null, data); return true; }))
            {
                line.Over.Cancel();
                return (1006, "the owner of the server turned the web of the resources off: /web on");
            }
        }
    }

    private bool TellSocket(uint owner, long ticket, string what, int number, string? text, byte[]? data = null)
    {
        if (Find(owner) is not { } r) return false;
        MpWriter w = new MpWriter().Array(4).Int(ticket).Text(what).Int(number);
        Whisper(r, "#socket", data is null ? w.Text(text) : w.TextBytes(data));
        return true;
    }

    private void SocketsWithout(uint instance)
    {
        foreach (Line line in _lines.Where(l => l.Key.Owner == instance).Select(l => l.Value).ToArray()) line.Over.Cancel();
    }
}
