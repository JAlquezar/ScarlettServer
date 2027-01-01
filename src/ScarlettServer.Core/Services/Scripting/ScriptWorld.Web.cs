using System.Net;
using System.Net.Http;
using System.Text;

namespace ScarlettServer.Services.Scripting;

/// <summary>What somebody asks to a resource through the web of the server.</summary>
/// <param name="Path">After the name of the resource, with what follows the "?".</param>
public sealed record WebQuestion(string Address, string Method, string Path, IReadOnlyList<(string Name, string Value)> Headers, byte[] Body);
public sealed record WebAnswer(int Status, IReadOnlyList<(string Name, string Value)> Headers, byte[] Body);

/// <summary>
/// The web, in both directions: PerformHttpRequest asks where <see cref="WebGate"/> lets it, and SetHttpHandler answers to who comes. The names are written in Lua
/// over this; the answers come back to the machine that asked as "#http" and "#web".
/// </summary>
public sealed partial class ScriptWorld
{
    private const int MaxWebBytes = 16 << 20, MaxAsking = 64, MaxAnswering = 64, WebSeconds = 60, AnswerSeconds = 30;

    private readonly WebGate _outside;
    private readonly HashSet<string> _toldPlaces = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, int> _asking = [];
    private readonly HashSet<uint> _serving = [];
    private readonly Dictionary<long, (uint Owner, TaskCompletionSource<WebAnswer?> Done)> _questions = [];
    private long _lastQuestion;

    private void DefineWeb()
    {
        Define("ScarlettAskWeb", (ResourceVm vm, ref MpReader a) =>
        {
            long ticket = a.ReadInt();
            string url = a.ReadString(), method = a.ReadString();
            byte[] body = a.ReadBytes().ToArray();
            List<(string, string)> headers = ReadHeaders(ref a);
            bool follow = a.ReadTruth();
            uint owner = vm.Instance;
            int now = _asking.GetValueOrDefault(owner);
            bool allowed = _s.Web();
            HttpRequestMessage? request = now >= MaxAsking || !allowed ? null : Request(url, method, body, headers);
            if (request is null)
            {
                string why = !allowed ? "the owner of the server turned the web of the resources off: /web on" : now >= MaxAsking ? $"{MaxAsking} requests are already waiting" : "the address must begin with http:// or https://, and the method must be one of the web";
                Post(() => TellPage(owner, ticket, 0, null, [], why));
                return Nothing;
            }
            _asking[owner] = now + 1;
            _ = AskAsync(owner, ticket, request, _outside.Client(follow));
            return Nothing;
        });
        Define("ScarlettServeWeb", (ResourceVm vm, ref MpReader a) => { if (a.ReadTruth()) _serving.Add(vm.Instance); else _serving.Remove(vm.Instance); return Nothing; });
        Define("ScarlettAnswerWeb", (ResourceVm vm, ref MpReader a) =>
        {
            long ticket = a.ReadInt();
            int status = (int)Math.Clamp(a.ReadInt(), 200, 599);
            List<(string, string)> headers = ReadHeaders(ref a);
            byte[] body = a.ReadBytes().ToArray();
            if (_questions.TryGetValue(ticket, out var q) && q.Owner == vm.Instance && _questions.Remove(ticket)) q.Done.TrySetResult(new WebAnswer(status, headers, body));
            return Nothing;
        });
    }

    /// <summary>A table of Lua: a map, or an empty list. A header with several values is a list.</summary>
    private static List<(string, string)> ReadHeaders(ref MpReader a)
    {
        var list = new List<(string, string)>();
        var one = new MpReader(a.ReadRaw());
        if (one.NextIsNil || !one.TryReadMapHeader(out int n)) return list;
        for (int i = 0; i < n; i++)
        {
            string name = one.ReadAsText();
            if (one.NextIsArray) { for (int left = one.ReadArrayHeader(); left > 0; left--) list.Add((name, one.ReadAsText())); }
            else list.Add((name, one.ReadAsText()));
        }
        return list;
    }

    private static HttpRequestMessage? Request(string url, string method, byte[] body, List<(string Name, string Value)> headers)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? address) || address.Scheme is not ("http" or "https") || method.Length is 0 or > 16 || !method.All(char.IsAsciiLetter)) return null;
        var request = new HttpRequestMessage(new HttpMethod(method), address);
        if (body.Length > 0 || method is "POST" or "PUT" or "PATCH") request.Content = new ByteArrayContent(body);
        foreach ((string name, string value) in headers)
            if (!request.Headers.TryAddWithoutValidation(name, value)) request.Content?.Headers.TryAddWithoutValidation(name, value);
        if (request.Headers.UserAgent.Count == 0) request.Headers.TryAddWithoutValidation("User-Agent", "Scarlett");
        return request;
    }

    private async Task AskAsync(uint owner, long ticket, HttpRequestMessage request, HttpClient client)
    {
        int status = 0;
        byte[]? body = null;
        string? problem = null, closed = null;
        var headers = new List<(string, string)>();
        try
        {
            using HttpResponseMessage r = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(WebSeconds));
            body = await ReadUpToAsync(await r.Content.ReadAsStreamAsync(limit.Token), MaxWebBytes, limit.Token);
            if (body is null) problem = $"the answer has more than {MaxWebBytes >> 20} MB";
            else
            {
                status = (int)r.StatusCode;
                foreach (var h in r.Headers.Concat(r.Content.Headers)) headers.Add((h.Key, string.Join(", ", h.Value)));
                if (status >= 400) problem = $"HTTP {status}: {Encoding.UTF8.GetString(body.AsSpan(0, Math.Min(body.Length, 4096)))}";
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or System.IO.IOException or OperationCanceledException or InvalidOperationException)
        {
            closed = (ex.InnerException as WebPlaceException)?.Place;
            problem = ex is OperationCanceledException ? $"no answer in {WebSeconds} seconds" : ex.InnerException is WebPlaceException not ? $"{not.Message}: /web allow {closed}" : ex.Message;
        }
        finally { request.Dispose(); }
        Post(() =>
        {
            if (_asking.TryGetValue(owner, out int n)) { if (n > 1) _asking[owner] = n - 1; else _asking.Remove(owner); }
            if (closed is not null) SayPlace(owner, closed);
            TellPage(owner, ticket, status, body, headers, problem);
        });
    }

    /// <summary>For the owner, once for each place.</summary>
    private void SayPlace(uint owner, string place)
    {
        if (Find(owner) is { } r && _toldPlaces.Count < 256 && _toldPlaces.Add($"{r.Vm.Name} {place}"))
            _s.Log("WARN", $"script:{r.Vm.Name}", $"It asked for {place}, that is inside the network of this server, and the request was not made. If you trust it: /web allow {place}");
    }

    /// <summary>Null when there is more than what is allowed.</summary>
    public static async Task<byte[]?> ReadUpToAsync(System.IO.Stream from, int most, CancellationToken ct)
    {
        using var kept = new System.IO.MemoryStream();
        byte[] piece = new byte[16 << 10];
        for (int n; (n = await from.ReadAsync(piece, ct)) > 0;)
        {
            if (kept.Length + n > most) return null;
            kept.Write(piece, 0, n);
        }
        return kept.ToArray();
    }

    private void TellPage(uint owner, long ticket, int status, byte[]? body, List<(string Name, string Value)> headers, string? problem)
    {
        if (Find(owner) is not { } r) return;
        var w = new MpWriter().Array(5).Int(ticket).Int(status);
        if (body is null) w.Raw(MpWriter.Nil); else w.TextBytes(body);
        Whisper(r, "#http", WriteHeaders(w, headers).Text(problem));
    }

    private static MpWriter WriteHeaders(MpWriter w, IReadOnlyList<(string Name, string Value)> headers)
    {
        List<(string Name, string Value)> once = headers.GroupBy(h => h.Name, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, string.Join(", ", g.Select(h => h.Value)))).ToList();
        w.Map(once.Count);
        foreach ((string name, string value) in once) w.Text(name).Text(value);
        return w;
    }

    /// <summary>Something that only one machine has to know.</summary>
    private void Whisper(Running r, string what, MpWriter args) =>
        Enter(r, VmEntry.Event, new MpWriter().Array(4).Text(what).Text("").Bool(false).TextBytes(args.ToArray()).ToArray());

    /// <summary>From the web of the server. Null when that resource does not answer to the web, or did not in time.</summary>
    public async Task<WebAnswer?> AskResourceAsync(string resource, WebQuestion question)
    {
        long number = 0;
        Task<WebAnswer?>? waiting = await Ask(() =>
        {
            if (!(_s.WebIn ?? _s.Web)() || Find(resource) is not { } r || !_serving.Contains(r.Vm.Instance)) return null;
            if (_questions.Values.Count(q => q.Owner == r.Vm.Instance) >= MaxAnswering) return Task.FromResult<WebAnswer?>(new WebAnswer(503, [], []));
            var done = new TaskCompletionSource<WebAnswer?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _questions[number = ++_lastQuestion] = (r.Vm.Instance, done);
            var w = new MpWriter().Array(6).Int(number).Text(question.Address).Text(question.Method).Text(question.Path);
            Whisper(r, "#web", WriteHeaders(w, question.Headers).TextBytes(question.Body));
            return done.Task;
        });
        if (waiting is null) return null;
        if (await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(AnswerSeconds))) == waiting) return await waiting;
        Post(() => _questions.Remove(number));
        return new WebAnswer(504, [], []);
    }

    private void WebWithout(uint instance)
    {
        _serving.Remove(instance);
        _asking.Remove(instance);
        SocketsWithout(instance);
        foreach ((long number, var q) in _questions.Where(q => q.Value.Owner == instance).ToArray())
        {
            _questions.Remove(number);
            q.Done.TrySetResult(new WebAnswer(503, [], []));
        }
    }
}
