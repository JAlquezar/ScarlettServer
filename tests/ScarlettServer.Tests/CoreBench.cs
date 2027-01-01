using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A server with some of the resources that come with it, and players that open menus and choose in them, as the page does.</summary>
internal sealed class CoreBench : IAsyncDisposable
{
    private readonly List<string> _log = [];
    private readonly List<ScriptClient> _here = [];

    /// <param name="on">The resources that are on, separated by spaces. The others that come with the server are off.</param>
    public CoreBench(string on, Action<ServerConfig>? configure = null, params (string Path, string Content)[] files)
    {
        string[] wanted = on.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Server = new UdpTestServer(c =>
        {
            c.EntityAuthority = "vehicles";
            c.BaseResources = string.Join(',', ScarlettServer.Services.Resources.BaseResources.Names.Except(wanted).Select(n => "-" + n));
            if (wanted.Contains("scarlett-roleplay")) c.GameMode = "roleplay";
            configure?.Invoke(c);
        }, host =>
        {
            host.Log += line => { lock (_log) _log.Add(line); };
            // What goes to the chat is in the language of the server: here always the same.
            File.WriteAllText(Path.Combine(host.BaseDirectory, "server.cfg"), "setr scarlett_language en\n");
            foreach ((string path, string content) in files)
            {
                string full = path == "server.cfg" ? Path.Combine(host.BaseDirectory, path) : Path.Combine(host.Resources.DirectoryPath, path);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, content);
            }
        });
    }

    public UdpTestServer Server { get; }
    public string[] Log { get { lock (_log) return [.. _log]; } }
    public string[] Complaints => [.. Log.Where(l => l.Contains("[script:") && !l.Contains("is not allowed to use") && (l.Contains("WARN") || l.Contains("ERROR") || l.Contains("^1") || l.Contains(".lua:")))];
    public void Do(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, Server.Host, Server.Config), line);

    /// <summary>What somebody sends only leaves while they are attended, and what one does is seen by another: here it is always everybody.</summary>
    public async Task<bool> Until(Func<bool> condition, int timeoutMs = 4000)
    {
        for (long end = Environment.TickCount64 + timeoutMs; ;)
        {
            foreach (ScriptClient c in _here.ToArray()) await c.Pump();
            if (condition()) return true;
            if (Environment.TickCount64 > end) return false;
            await Task.Delay(15);
        }
    }

    public Task Quiet(int ms = 300) => Until(() => false, ms);

    public async Task Say(string text) =>
        Assert.True(await Until(() => Log.Any(l => l.Contains(text))), $"'{text}' was not said:\n{string.Join("\n", Log)}");

    public (long Cash, long Bank) Money(string id) => Server.Host.Players.GetById(id)!.Stats is var m ? (m.Money, m.Bank) : default;

    public async Task<Person> EnterAsync(string id, string name, double x = 0, bool admin = false, ScarlettServer.Services.Net.EntityClient? game = null)
    {
        if (admin) Server.Host.Access.SetRole(id, "admin");
        ScriptClient c = await ScriptClient.EnterAsync(Server, id, name, x: x, game: game);
        _here.Add(c);
        return new Person(this, c);
    }

    /// <summary>Somebody goes out: nobody attends to them any more.</summary>
    public void Forget(Person person) => _here.Remove(person.Client);

    public ValueTask DisposeAsync() => Server.DisposeAsync();

    /// <summary>What a script sent, as JSON. A text in two languages is the English one.</summary>
    public static JsonNode? Read(byte[] data) { var a = new MpReader(data); return Read(ref a); }

    private static JsonNode? Read(ref MpReader a)
    {
        if (a.NextIsNil) { a.ReadRaw(); return null; }
        if (a.TryReadMapHeader(out int pairs))
        {
            var map = new JsonObject();
            for (int i = 0; i < pairs; i++) { string key = a.ReadAsText(); map[key] = Read(ref a); }
            return map.Count == 2 && map.ContainsKey("en") && map.ContainsKey("es") ? map["en"]!.DeepClone() : map;
        }
        if (a.NextIsArray)
        {
            var list = new JsonArray();
            for (int i = a.ReadArrayHeader(); i > 0; i--) list.Add(Read(ref a));
            return list;
        }
        MpReader again = a;
        try { (double x, double y, double z) = again.ReadVector(); a = again; return new JsonArray(x, y, z); }
        catch (Exception e) when (e is not OutOfMemoryException) { return JsonValue.Create(a.ReadAsText()); }
    }

    internal sealed class Person(CoreBench bench, ScriptClient client)
    {
        private int _seen;
        public ScriptClient Client => client;
        public int Number => client.Number;

        public IEnumerable<JsonArray> Events(string name, int since = 0) =>
            client.Got.Skip(since).Where(m => m.Kind == ScriptMessageKind.Event && m.Name == name).Select(m => Read(m.Data)!.AsArray());

        /// <summary>What reached the screen: the notices of the core, or the chat without it.</summary>
        public List<string> Notices => [.. Events("scarlett:notify").Select(e => $"{e[0]}"), .. Events("chat:addMessage").Select(e => $"{e[0]!["args"]!.AsArray()[^1]}")];

        public void Type(string order) => client.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: order));

        private string State => $"Open: {(IsOpen ? Title + ": " + string.Join(" / ", Labels) : "none")}. Said: {string.Join(" / ", Notices)}\n{string.Join("\n", bench.Log.TakeLast(12))}";

        public async Task Told(string text) => Assert.True(await bench.Until(() => Notices.Any(n => n.Contains(text))), $"'{text}' was not said. {State}");

        /// <summary>Does it, and waits for the notice that comes after.</summary>
        public async Task Told(string text, Func<Task> act)
        {
            int before = Notices.Count(n => n.Contains(text));
            await act();
            Assert.True(await bench.Until(() => Notices.Count(n => n.Contains(text)) > before), $"'{text}' was not said. {State}");
        }

        public Task Told(string text, string order) => Told(text, () => { Type(order); return Task.CompletedTask; });

        public JsonArray? Last => Events("scarlett:menu").LastOrDefault();
        public bool IsOpen => Last is { Count: > 1 } m && m[1] is not null;
        public int Token => (int)double.Parse($"{Last![0]}", System.Globalization.CultureInfo.InvariantCulture);
        public JsonNode Menu => Last![1]!;
        public string Title => $"{Menu["title"]}";
        public string[] Labels => [.. Menu["options"]!.AsArray().Select(o => $"{o!["label"]}")];
        public JsonNode Option(string label) => Menu["options"]!.AsArray().FirstOrDefault(o => $"{o!["label"]}" == label) ?? throw new Xunit.Sdk.XunitException($"'{label}' is not in [{Title}]: {string.Join(" / ", Labels)}");

        /// <summary>Waits for the next menu that the server sends, and that its title is this one.</summary>
        public async Task Sees(string title)
        {
            Assert.True(await bench.Until(() => client.Got.Count(m => m.Name == "scarlett:menu") > _seen && IsOpen && Title == title), $"The menu '{title}' did not open. {State}");
            _seen = client.Got.Count(m => m.Name == "scarlett:menu");
        }

        public async Task Opens(string order, string title) { _seen = client.Got.Count(m => m.Name == "scarlett:menu"); Type(order); await Sees(title); }

        public void Send(int token, int index, Action<MpWriter>? value = null)
        {
            _seen = client.Got.Count(m => m.Name == "scarlett:menu");
            MpWriter w = new MpWriter().Array(value is null ? 2 : 3).Int(token).Int(index);
            value?.Invoke(w);
            client.Emit("scarlett:menu:pick", w);
        }

        public void Pick(string label, Action<MpWriter>? value = null)
        {
            Option(label);
            Send(Token, Array.IndexOf(Labels, label) + 1, value);
        }

        /// <summary>Chooses it, and waits for what is drawn after.</summary>
        public async Task Picks(string label, string then, Action<MpWriter>? value = null) { Pick(label, value); await Sees(then); }
        public async Task Back(string then) { Send(Token, 0); await Sees(then); }
        public async Task Closed() => Assert.True(await bench.Until(() => !IsOpen), $"It did not close. {State}");
    }
}
