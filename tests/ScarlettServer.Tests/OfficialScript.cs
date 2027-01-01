using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A server with some of the scripts of the folder "bazaar", as its owner has them after installing them.</summary>
internal sealed class OfficialScript : IAsyncDisposable
{
    private readonly List<string> _log = [];
    private readonly string _id;

    public OfficialScript(string id, Action<ServerConfig>? configure = null, Action<ServerApiHost>? prepare = null)
    {
        _id = id;
        Server = new UdpTestServer(c => { c.EntityAuthority = "vehicles"; configure?.Invoke(c); }, host =>
        {
            Listen(host);
            Copy(Path.Combine(Repo, "bazaar", id), Path.Combine(host.Resources.DirectoryPath, id));
            prepare?.Invoke(host);
        });
    }

    public UdpTestServer Server { get; }

    /// <summary>The log of a server that restarts is the same one.</summary>
    public void Listen(ServerApiHost host) => host.Log += line => { lock (_log) _log.Add(line); };

    public static string Repo
    {
        get
        {
            string repo = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(repo, "locales", "en.json")) || !Directory.Exists(Path.Combine(repo, "src"))) repo = Path.GetDirectoryName(repo)!;
            return repo;
        }
    }

    private static void Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    public string Folder => Path.Combine(Server.Host.Resources.DirectoryPath, _id);
    public string[] Log { get { lock (_log) return [.. _log]; } }
    /// <summary>What a script of the server complained about.</summary>
    public string[] Complaints => [.. Log.Where(l => l.Contains("[script:") && (l.Contains("WARN") || l.Contains("ERROR")))];

    public void Do(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, Server.Host, Server.Config), line);

    public Task<ScriptClient> EnterAsync(string id, string name, double x = 0) => ScriptClient.EnterAsync(Server, id, name, x: x);

    /// <summary>The player writes an order in the chat and waits for the answer with this key. Returns what came with it.</summary>
    public async Task<string> Ask(ScriptClient c, string order, string key)
    {
        if (_id == "scarlett-garage") await Task.Delay(260);  // it does not listen to somebody who writes without stopping
        int before = c.Got.Count;
        c.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: order));
        return await Hear(c, key, before);
    }

    /// <summary>A race counts for four seconds before it starts: what is waited for has to fit with room to spare.</summary>
    private const int SlowMs = 10_000;

    public async Task<string> Hear(ScriptClient c, string key, int since = 0)
    {
        IEnumerable<string> Told() => c.Got.Skip(since).Where(m => m.Kind == ScriptMessageKind.Event && (m.Name == _id + ":tell" || m.Name == _id + ":page:tell")).Select(m => Words(m.Data));
        try { await c.Until(() => Told().Any(t => t.Split('|')[0] == key), $"'{key}' was not said", SlowMs); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Assert.Fail($"'{key}' was not said, but: {string.Join(" / ", Told())}\n{string.Join("\n", Complaints)}"); }
        return Told().Last(t => t.Split('|')[0] == key);
    }

    private int _marks;

    /// <summary>What a page asks for with kit.lua. Each one has its own mark, except when the test says it. "about" writes a map.</summary>
    public void Order(ScriptClient c, string name, Action<MpWriter>? about = null, string? mark = null)
    {
        var w = new MpWriter().Array(3).Text(name);
        if (about is null) w.Map(0); else about(w);
        c.Emit(_id + ":page:order", w.Text(mark ?? $"mark-{++_marks}"));
    }

    /// <summary>The same, and what the page draws after it.</summary>
    public async Task<string> State(ScriptClient c, string name, Action<MpWriter>? about = null, string? mark = null, int wait = 0)
    {
        await c.Quiet(Math.Max(60, wait));  // what others did is already here, and does not look like the answer
        int before = c.Got.Count;
        Order(c, name, about, mark);
        return await Event(c, "page:state", before);
    }

    /// <summary>
    /// A game says all the time what it is in. These ones only while the test waits for them, so an order could arrive before the first time.
    /// </summary>
    public async Task Seated(params (ScriptClient Client, string Id, Driver Car)[] people)
    {
        foreach ((ScriptClient client, string id, Driver car) in people)
            await client.Until(() => Server.Relay.FindPlayer(id)?.VehicleNetId == car.Car, $"the server does not see {id} in the car");
    }

    /// <summary>The player drives a car, that goes where the test says. It tells its position as often as a game does.</summary>
    public sealed class Driver
    {
        private uint _sequence = 1000;
        public double X, Y, Z;
        public uint Car;

        public Driver(OfficialScript s, ScriptClient c, string id, double x = 0, double y = 0)
        {
            (X, Y) = (x, y);
            Car = s.Server.Relay.CreateScriptEntity("test", Snet2EntityKind.Vehicle, 0x1234567890ABCDEF, x, y, 0, 0, 0);
            Assert.NotEqual(0u, Car);
            c.Extra = () => [(UdpTestServer.Movement(id, ++_sequence, X, Y, car: Car, z: Z), false)];
        }
    }

    /// <summary>The arguments of an event, "bought|Emperor Sultan|1".</summary>
    public static string Words(byte[] data)
    {
        var a = new MpReader(data);
        var words = new List<string>();
        int count = a.ReadArrayHeader();
        for (int i = 0; i < count; i++)
        {
            if (a.TryReadMapHeader(out int pairs)) { for (int p = 0; p < pairs; p++) { a.ReadRaw(); words.Add(a.ReadAsText()); } }  // { money = 250 } is "250"
            else if (a.NextIsArray) { a.ReadRaw(); words.Add("[]"); }
            else words.Add(a.ReadAsText());
        }
        return string.Join('|', words);
    }

    /// <summary>The last event with this name, with everything inside: [shop,{cash:5000,cars:[]}].</summary>
    public async Task<string> Event(ScriptClient c, string name, int since = 0)
    {
        ScriptMessage? Last() => c.Got.Skip(since).LastOrDefault(m => m.Kind == ScriptMessageKind.Event && m.Name == _id + ":" + name);
        try { await c.Until(() => Last() is not null, $"'{name}' did not come"); }
        catch (Exception ex) when (ex is not OperationCanceledException) { Assert.Fail($"{ex.Message}\n{string.Join(" / ", c.Got.Skip(since).Where(m => m.Kind == ScriptMessageKind.Event).Select(m => m.Name + " " + Whole(m.Data)))}\n{string.Join("\n", Complaints)}"); }
        return Whole(Last()!.Data);
    }

    public static string Whole(byte[] data)
    {
        var reader = new MpReader(data);
        return Whole(ref reader);
    }

    private static string Whole(ref MpReader a)
    {
        var parts = new List<string>();
        if (a.TryReadMapHeader(out int pairs))
        {
            for (int i = 0; i < pairs; i++) parts.Add(a.ReadAsText() + ":" + Whole(ref a));
            return "{" + string.Join(',', parts) + "}";
        }
        if (!a.NextIsArray) return a.ReadAsText();
        for (int i = a.ReadArrayHeader(); i > 0; i--) parts.Add(Whole(ref a));
        return "[" + string.Join(',', parts) + "]";
    }

    public ValueTask DisposeAsync() => Server.DisposeAsync();
}
