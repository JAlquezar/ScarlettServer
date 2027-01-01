using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using ScarlettServer.Services;

namespace ScarlettServer.Tests;

/// <summary>
/// The first day of two people in a server of ESX or QBCore, as its authors publish them and without anything written by hand: they
/// make a character, get paid, pay each other, change jobs, use a thing, leave and come back, and the server restarts in between.
/// The server, the engine, the network and the client of the plugin are the real ones. The game and the hand on the pages are not.
/// host story &lt;client.exe&gt; &lt;temporary folder&gt; &lt;result.json&gt; &lt;esx|qb&gt; &lt;folder of resources&gt;
/// </summary>
internal static partial class FrameworkStory
{
    private sealed record Step(string Name, bool Ok, string Detail);
    private sealed record Sheet(string? Id, string? Name, string? Job, int Grade, long Cash, long Bank, Dictionary<string, int>? Items, int? Slot, string? Place);

    private static readonly List<Step> Steps = [];
    private static readonly List<string> Server = [];
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [GeneratedRegex(@"\[(?:ERROR|WARN)\]\s*(\[[^\]]+\]\s*.*)", RegexOptions.Singleline)]
    private static partial Regex Bad();

    private static void Check(string name, bool ok, string detail = "")
    {
        Steps.Add(new Step(name, ok, detail));
        Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name}{(detail.Length > 0 ? "  (" + detail + ")" : "")}");
    }

    public static async Task<int> RunAsync(string[] args)
    {
        I18n.Apply(args.Length > 5 ? args[5] : "en");
        (string exe, string temp, string result, string kind, string root) = (args[0], args[1], args[2], args[3], args[4]);
        if (kind == "ox") return await RunOxAsync(exe, temp, result, root);
        bool esx = kind == "esx", empty = root == "install";
        void Hear(ServerApiHost host) => host.Log += line => { lock (Server) Server.Add(line); };
        await using var srv = new UdpTestServer(c =>
        {
            c.MaxPlayers = 8;
            c.BaseResources = "";  // as it comes: with the chat, the phone and the bank of Scarlett
            c.ResourceWeb = false;
        }, host =>
        {
            Hear(host);
            if (empty) return;
            CopyAll(root, host.Resources.DirectoryPath);
            PutStory(host);
        });

        void PutStory(ServerApiHost host)
        {
            string story = Path.Combine(host.Resources.DirectoryPath, "story");
            Directory.CreateDirectory(story);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "story", kind + ".lua"), Path.Combine(story, "server.lua"));
            File.WriteAllText(Path.Combine(story, "fxmanifest.lua"), $"fx_version 'cerulean'\ngame 'gta5'\nserver_script 'server.lua'\ndependency '{(esx ? "es_extended" : "qb-core")}'\n");
        }

        if (empty)
        {
            // What the guide says to somebody that has never put one: one order, and nothing else.
            string set = esx ? "esx" : "qbcore";
            ConsoleCommandProcessor.TryExecute($"/bazaar install {set}", srv.Host, srv.Config);
            string? Answer() { lock (Server) return Server.FirstOrDefault(l => l.Contains("[ADMIN] [bazaar]", StringComparison.Ordinal) || l.Contains("[WARN] [bazaar]", StringComparison.Ordinal)); }
            await Until(() => Answer() is not null, 280);
            Check("an empty server gets it with one order", srv.Host.CoreOf(set) is { Running: true }, Answer() ?? "nothing was said");
            root = Path.Combine(srv.Host.Resources.DirectoryPath, "[bazaar]", set);
            PutStory(srv.Host);
            srv.Host.Resources.ScanAndReload();
            srv.Host.SetResourceRunning("story", true);
        }

        string[] mine = [.. Directory.EnumerateFiles(root, "fxmanifest.lua", SearchOption.AllDirectories).Select(f => Path.GetFileName(Path.GetDirectoryName(f)!).ToLowerInvariant()).Distinct().Order()];
        await Until(() => mine.All(srv.Host.Resources.IsRunning), 40);
        await Task.Delay(2500);
        string[] off = [.. mine.Where(n => !srv.Host.Resources.IsRunning(n))];
        Check("every resource starts in the server", off.Length == 0, off.Length == 0 ? $"{mine.Length}" : string.Join(" ", off));

        await using var ana = new Person(srv, exe, temp, "ana", "Ana");
        await using var bea = new Person(srv, exe, temp, "bea", "Bea");
        IPlay play = esx ? new EsxPlay() : new QbPlay();
        try
        {
            await Task.WhenAll(ana.EnterAsync(), bea.EnterAsync());
            Check("both enter, and every client script runs", ana.Entered && bea.Entered, $"{ana.Running} resources");
            await Task.WhenAll(play.Create(ana, "Ana", "Prado", woman: true), play.Create(bea, "Bea", "Soto", woman: true));
            Sheet a = await SheetOf(srv, ana), b = await SheetOf(srv, bea);
            Check("each one has the character that it wrote", a.Name == "Ana Prado" && b.Name == "Bea Soto" && a.Id != b.Id, $"{a.Name}: {a.Job}, {a.Cash} in cash, {a.Bank} in the bank");

            Check("both stand on the ground of this map, and can walk", await Stands(ana) && await Stands(bea), $"{ana.Seen("STANDS ")} / {bea.Seen("STANDS ")}");

            // The second trousers of the game that is invented are 4002.
            bool Trousers() => ana.Seen("WEARS ")?.Split(' ').Contains("4002") == true;
            Check("the trousers that it chooses in the clothes menu are put on", await Until(Trousers, 8), ana.Seen("WEARS ") ?? "nothing was put on");

            // Its pay arrives by itself after some minutes, and the clock of the scripts is put forward.
            long before = a.Bank;
            for (int i = 0; i < 4 && a.Bank == before; i++) { srv.Host.ScriptWorld!.Skip(TimeSpan.FromMinutes(esx ? 7.1 : 10.1)); await Task.Delay(1500); a = await SheetOf(srv, ana); }
            Check("the pay arrives", a.Bank > before, $"{before} -> {a.Bank}");

            ConsoleCommandProcessor.TryExecute(esx ? $"/giveaccountmoney {ana.Number} money 300" : $"/givemoney {ana.Number} cash 300", srv.Host, srv.Config);
            await Task.Delay(400);
            (a, b) = (await SheetOf(srv, ana), await SheetOf(srv, bea));
            (long cashA, long cashB) = (a.Cash, b.Cash);
            foreach (Person p in new[] { ana, bea }) ConsoleCommandProcessor.TryExecute($"/bucket {p.Id} 0", srv.Host, srv.Config);  // they leave the flat that QBCore gives to each one
            await ana.Tell("PLACE 10 10 0");
            await bea.Tell("PLACE 11 10 0");
            await Task.Delay(1500);
            await play.Pay(ana, bea, 120);
            await Until(async () => (b = await SheetOf(srv, bea)).Cash != cashB, 8);
            a = await SheetOf(srv, ana);
            Check("one pays the other, and the money adds up", a.Cash == cashA - 120 && b.Cash == cashB + 120, $"{cashA} -> {a.Cash}, {cashB} -> {b.Cash}");

            ConsoleCommandProcessor.TryExecute($"/setjob {ana.Number} police 1", srv.Host, srv.Config);
            await Until(async () => (a = await SheetOf(srv, ana)).Job == "police", 6);
            Check("it changes jobs", a is { Job: "police", Grade: 1 }, $"{a.Job} {a.Grade}");

            string food = esx ? "bread" : "sandwich";
            int had = a.Items?.GetValueOrDefault(food) ?? 0;
            ConsoleCommandProcessor.TryExecute($"/giveitem {ana.Number} {food} 3", srv.Host, srv.Config);
            await Until(async () => (a = await SheetOf(srv, ana)).Items?.GetValueOrDefault(food) == had + 3, 6);
            int got = a.Items?.GetValueOrDefault(food) ?? 0;
            await play.Use(ana, food, a.Slot ?? 0);
            await Until(async () => (a = await SheetOf(srv, ana)).Items?.GetValueOrDefault(food) == got - 1, 12);
            Check("it uses a thing of its inventory", got == had + 3 && a.Items?.GetValueOrDefault(food) == got - 1, $"{food}: {had} -> {got} -> {a.Items?.GetValueOrDefault(food)}");

            string number = await PhoneAsync(srv, ana, bea);
            a = await SheetOf(srv, ana);

            await ana.LeaveAsync();
            await Task.Delay(2500);
            await ana.EnterAsync();
            await play.Choose(ana);
            Sheet back = await SheetOf(srv, ana);
            Check("it leaves, comes back and is who it was", Same(a, back) && await Stands(ana), $"{Tell(back)}, {ana.Seen("STANDS ")}");
            Check("it comes back with the trousers that it had chosen", await Until(Trousers, 12), ana.Seen("WEARS ") ?? "nothing was put on");
            a = back;
            b = await SheetOf(srv, bea);

            await ana.LeaveAsync();
            await bea.LeaveAsync();
            await Task.Delay(2500);
            await srv.RestartAsync(Hear);
            await Until(() => mine.All(srv.Host.Resources.IsRunning), 40);
            await Task.Delay(2500);
            await Task.WhenAll(ana.EnterAsync(), bea.EnterAsync());
            await Task.WhenAll(play.Choose(ana), play.Choose(bea));
            (Sheet a2, Sheet b2) = (await SheetOf(srv, ana), await SheetOf(srv, bea));
            Check("the server restarts and both are who they were", Same(a, a2) && Same(b, b2), Tell(a2) + " / " + Tell(b2));
            JsonElement bank = await Open(ana, "bank", "scarlett-bank");
            Check("their phone keeps its number and what it moved", bank.GetProperty("number").GetString() == number && bank.GetProperty("moves").EnumerateArray().Any(m => m.TryGetProperty("w", out JsonElement w) && w.GetString() == "Dinner"), number);
            await ana.LeaveAsync();
            await bea.LeaveAsync();
        }
        catch (Exception ex) when (ex is StoryException or HttpRequestException or JsonException or IOException or InvalidOperationException) { Check(ex is StoryException ? ex.Message : ex.ToString(), false); }

        return await FinishAsync(kind, result, mine, off, ana, bea);
    }

    private static async Task<int> FinishAsync(string kind, string result, string[] mine, string[] off, Person ana, Person bea)
    {
        (string Who, string Text)[] problems;
        lock (Server) problems = [.. Server.Select(l => Bad().Match(l)).Where(m => m.Success).Select(m => ("server", m.Groups[1].Value))];
        problems = [.. problems, .. ana.Problems.Concat(bea.Problems).Select(p => ("client", p))];
        var grouped = problems.GroupBy(p => p).Select(g => new { Side = g.Key.Who, Text = g.Key.Text.Length > 500 ? g.Key.Text[..500] : g.Key.Text, Times = g.Count() }).ToList();
        foreach (var p in grouped) Console.WriteLine($"     {p.Side} x{p.Times} {p.Text}");
        await File.WriteAllTextAsync(result, JsonSerializer.Serialize(new { Kind = kind, Resources = mine, Off = off, Steps, Problems = grouped, ana.Idle }, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        if (Environment.GetEnvironmentVariable("SCARLETT_BENCH_LOG") is { } log)
        {
            lock (Server) File.WriteAllLines(Path.Combine(log, $"story-{kind}-server.log"), Server);
            foreach (Person p in new[] { ana, bea }) File.WriteAllLines(Path.Combine(log, $"story-{kind}-{p.Id}.log"), p.All);
        }
        int bad = Steps.Count(s => !s.Ok);
        Console.WriteLine(bad == 0 ? $"ALL OK {kind}" : $"FAILED {kind}: {bad}");
        return 0;
    }

    // ---------------------------------------------------------------- the phone of Scarlett, with the money and the character of the framework

    private static int _marks;

    private static JsonElement? State(Person p, string resource, int from) =>
        p.Seen($"SAY {resource} ", l => l.Contains("\"type\":\"state\"", StringComparison.Ordinal), from) is { } line ? JsonDocument.Parse(line[$"SAY {resource} ".Length..]).RootElement.GetProperty("state").Clone() : null;

    private static async Task<JsonElement> Open(Person p, string app, string resource)
    {
        int from = p.Now;
        if (p.Inside is { } before) await p.Post(before, "close", new { });
        else await p.Tell(p.Seen("RUNS qb-phone") is null ? "COMMAND /phone" : "COMMAND /apps");  // two phones do not open with the same order
        await Task.Delay(200);
        await p.Post("scarlett-phone", "touch", new { id = app });
        await p.Post(resource, "opened", new { });
        p.Inside = resource;
        JsonElement? state = null;
        if (!await Until(() => (state = State(p, resource, from)) is not null, 8)) throw new StoryException($"{p.Id}: the page of {app} gets nothing");
        return state!.Value;
    }

    /// <summary>What the page of an application asks for, and how it is drawn after it.</summary>
    private static async Task<JsonElement> Ask(Person p, string resource, string order, object about, string? mark = null)
    {
        await Task.Delay(550);  // the pause between two orders of the same player
        int from = p.Now;
        await p.Post(resource, "order", new { order, about, mark = mark ?? $"story-{++_marks}" });
        JsonElement? state = null;
        if (!await Until(() => (state = State(p, resource, from)) is not null, 8)) throw new StoryException($"{p.Id}: {resource} does not answer to {order}");
        return state!.Value;
    }

    private static async Task<string> PhoneAsync(UdpTestServer srv, Person ana, Person bea)
    {
        const string Bank = "scarlett-bank", Contacts = "scarlett-contacts";
        Sheet a = await SheetOf(srv, ana), b = await SheetOf(srv, bea);
        JsonElement mine = await Open(ana, "bank", Bank), theirs = await Open(bea, "bank", Bank);
        string number = mine.GetProperty("number").GetString()!, to = theirs.GetProperty("number").GetString()!;
        Check("the bank shows the money of the character", (mine.GetProperty("cash").GetInt64(), mine.GetProperty("bank").GetInt64()) == (a.Cash, a.Bank) && theirs.GetProperty("bank").GetInt64() == b.Bank && number != to, $"{number}: {a.Cash} and {a.Bank}");
        string?[] near = [.. mine.GetProperty("people").EnumerateArray().Select(p => p.GetProperty("name").GetString())];
        Check("it offers the character that is near, by its name", near.SequenceEqual(["Bea Soto"]), $"{string.Join(", ", near)}: {a.Place} and {b.Place}");

        await Ask(ana, Bank, "send", new { to, amount = 75, why = "Dinner" }, "the-same-one");
        await Ask(ana, Bank, "send", new { to, amount = 75, why = "Dinner" }, "the-same-one");
        (Sheet a2, Sheet b2) = (await SheetOf(srv, ana), await SheetOf(srv, bea));
        Check("it sends once, also when the request arrives twice", a2.Bank == a.Bank - 75 && b2.Bank == b.Bank + 75, $"{a.Bank} -> {a2.Bank}, {b.Bank} -> {b2.Bank}");

        foreach (object amount in new object[] { 0, -50, 1.5, 1e300, "all", "-5", true, a2.Bank + 1, new { }, new[] { 5 } }) await Ask(ana, Bank, "send", new { to, amount });
        foreach (object whom in new object[] { number, "0000000", "", bea.Number, new[] { to } }) await Ask(ana, Bank, "send", new { to = whom, amount = 10 });
        foreach (object amount in new object[] { -1, 0.5, a2.Cash + 1 }) await Ask(ana, Bank, "deposit", new { amount });
        (Sheet a3, Sheet b3) = (await SheetOf(srv, ana), await SheetOf(srv, bea));
        Check("what a page invents moves nothing", (a3.Cash, a3.Bank, b3.Cash, b3.Bank) == (a2.Cash, a2.Bank, b2.Cash, b2.Bank), $"{a3.Cash}, {a3.Bank}, {b3.Cash}, {b3.Bank}");

        mine = await Ask(ana, Bank, "deposit", new { amount = 30 });
        Sheet a4 = await SheetOf(srv, ana);
        Check("cash goes to the bank, as one movement", a4.Cash == a3.Cash - 30 && a4.Bank == a3.Bank + 30 && mine.GetProperty("moves")[0].GetProperty("a").GetInt64() == 30 && mine.GetProperty("moves")[1].GetProperty("a").GetInt64() == -75, $"{a3.Cash} -> {a4.Cash}, {a3.Bank} -> {a4.Bank}");

        await Open(ana, "contacts", Contacts);
        JsonElement book = await Ask(ana, Contacts, "keep", new { number = to, name = "Bea from work" });
        await Open(bea, "messages", Contacts);
        await Ask(ana, Contacts, "send", new { to, text = "See you at eight" });
        JsonElement? got = null;
        await Until(() => (got = State(bea, Contacts, 0)) is { } g && g.GetProperty("chats").ToString().Contains("See you at eight", StringComparison.Ordinal), 8);
        Check("a contact is kept, and a message arrives", book.GetProperty("contacts")[0].GetProperty("name").GetString() == "Bea from work" && got?.GetProperty("chats").ToString().Contains(number, StringComparison.Ordinal) == true, got?.GetProperty("chats").ToString() ?? "nothing");
        return number;
    }

    private static bool Same(Sheet a, Sheet b) => a.Id == b.Id && a.Name == b.Name && a.Job == b.Job && a.Grade == b.Grade && a.Cash == b.Cash && a.Bank == b.Bank
        && (a.Items ?? []).OrderBy(i => i.Key, StringComparer.Ordinal).SequenceEqual((b.Items ?? []).OrderBy(i => i.Key, StringComparer.Ordinal));
    private static string Tell(Sheet s) => $"{s.Name}, {s.Job} {s.Grade}, {s.Cash} in cash, {s.Bank} in the bank, {s.Items?.Count ?? 0} kinds of things";

    private static async Task<Sheet> SheetOf(UdpTestServer srv, Person who)
    {
        int from;
        lock (Server) from = Server.Count;
        ConsoleCommandProcessor.TryExecute($"/story {who.Number}", srv.Host, srv.Config);
        string mark = $"STORY {who.Number} ";
        string? line = null;
        await Until(() => { lock (Server) line = Server.Skip(from).FirstOrDefault(l => l.Contains(mark, StringComparison.Ordinal)); return line is not null; }, 5);
        if (line is null) throw new StoryException($"the server does not answer about {who.Id}");
        string json = line[(line.IndexOf(mark, StringComparison.Ordinal) + mark.Length)..].Trim();
        return JsonSerializer.Deserialize<Sheet>(json.Replace("\"items\":[]", "\"items\":{}"), Web)!;
    }

    /// <summary>The ground of the bench is flat, at four metres. The places of GTA V are at theirs.</summary>
    private static Task<bool> Stands(Person p) => Until(async () =>
    {
        await p.Tell("WHERE");
        await Task.Delay(150);
        return p.Seen("STANDS ")?.Split(' ') is [_, _, _, var z, "free"] && Math.Abs(double.Parse(z, System.Globalization.CultureInfo.InvariantCulture) - 5) < 1.6;
    }, 12);

    private static Task<bool> Until(Func<bool> done, double seconds) => Until(() => Task.FromResult(done()), seconds);
    private static async Task<bool> Until(Func<Task<bool>> done, double seconds)
    {
        for (long end = Environment.TickCount64 + (long)(seconds * 1000); Environment.TickCount64 < end; await Task.Delay(100)) if (await done()) return true;
        return await done();
    }

    private static void CopyAll(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private sealed class StoryException(string message) : Exception(message);

    /// <summary>Somebody at a computer. Their game is invented, and this writes what their hand does on the pages.</summary>
    private sealed class Person(UdpTestServer srv, string exe, string temp, string id, string name) : IAsyncDisposable
    {
        private readonly List<string> _lines = [];
        private Process? _process;
        private Task _reading = Task.CompletedTask;
        private int _from;

        public string Id => id;
        /// <summary>The resource whose page is in their phone.</summary>
        public string? Inside { get; set; }
        public long Number { get; private set; }
        public bool Entered => Seen("ENTERED") is not null;
        public int Running { get { lock (_lines) return _lines.Skip(_from).Count(l => l.StartsWith("RUNS ", StringComparison.Ordinal)); } }
        public string[] All { get { lock (_lines) return [.. _lines]; } }
        public string[] Problems => [.. All.Where(l => l.StartsWith("PROBLEM ", StringComparison.Ordinal)).Select(l => l[8..])];
        public string[] Idle => [.. All.Where(l => l.StartsWith("SAID ", StringComparison.Ordinal) && l.Contains(" does nothing here: ", StringComparison.Ordinal)).Select(l => l[5..]).Distinct().Order()];

        public async Task EnterAsync()
        {
            string dir = Path.Combine(temp, id);
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, "scarlett_session.key"), JoinHelper.Hex(JoinHelper.SessionSeedOf(id)));
            string token;
            using (HttpResponseMessage answer = await srv.Http.JoinAsync(new { playerId = id, playerName = name }))
            {
                using JsonDocument said = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
                if (!answer.IsSuccessStatusCode) throw new StoryException($"{id} is not let in: {said.RootElement}");
                token = said.RootElement.GetProperty("sessionToken").GetString()!;
            }
            Inside = null;
            lock (_lines) _from = _lines.Count;
            _process = Process.Start(new ProcessStartInfo(exe, [dir, $"127.0.0.1:{srv.Config.RelayPort}", id, token, "240", "guided"])
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true, StandardOutputEncoding = System.Text.Encoding.UTF8,
                Environment = { ["SCARLETT_API"] = $"http://localhost:{srv.Config.InfoPort}" },
            })!;
            Process p = _process;
            _reading = Task.Run(async () => { while (await p.StandardOutput.ReadLineAsync() is { } line) lock (_lines) _lines.Add(line); });
            if (!await Until(() => Seen("RUNS ") is not null, 40)) throw new StoryException($"{id} does not get to the scripts");
            Number = await srv.Host.ScriptWorld!.Ask(() => srv.Host.ScriptWorld.NumberOf(id));
        }

        public async Task LeaveAsync()
        {
            if (_process is not { } p) return;
            _process = null;
            try { await p.StandardInput.WriteLineAsync("END"); } catch (IOException) { /* it had already gone */ }
            if (!p.WaitForExit(5000)) p.Kill();
            await _reading;
            p.Dispose();
        }

        public Task Tell(string order) => _process!.StandardInput.WriteLineAsync(order);

        /// <summary>The last line that begins so since it entered.</summary>
        public string? Seen(string start, Func<string, bool>? also = null, int from = 0) { lock (_lines) return _lines.Skip(Math.Max(_from, from)).LastOrDefault(l => l.StartsWith(start, StringComparison.Ordinal) && (also is null || also(l))); }
        public int Now { get { lock (_lines) return _lines.Count; } }

        public async Task Wait(string what, string start, Func<string, bool>? also = null, double seconds = 20, int from = 0)
        {
            if (!await Until(() => Seen(start, also, from) is not null, seconds)) throw new StoryException($"{id}: {what} does not happen");
        }

        /// <summary>What the page of a resource posts, and its answer.</summary>
        public async Task<string> Post(string resource, string what, object body, double seconds = 20, bool optional = false)
        {
            int from = Now;
            await Tell($"CALL {resource} {what} {JsonSerializer.Serialize(body)}");
            string? called = null;
            await Until(() => (called = Seen("CALLED ", from: from)) is not null, 5);
            string mark = $"ANSWER {called?[7..]} ";
            string? answer = null;
            if (!await Until(() => (answer = Seen(mark, from: from)) is not null, optional ? 1 : seconds)) return optional ? "" : throw new StoryException($"{id}: the page of {resource} asks for {what} and nobody answers");
            return answer![mark.Length..];
        }

        public async ValueTask DisposeAsync() => await LeaveAsync();
    }

    private interface IPlay
    {
        Task Create(Person p, string first, string last, bool woman);
        Task Choose(Person p);
        Task Pay(Person from, Person to, int amount);
        Task Use(Person p, string item, int slot);
    }

    private static Func<string, bool> Has(string text) => l => l.Contains(text, StringComparison.Ordinal);
    private static async Task Spawned(Person p, int from)
    {
        if (!await Until(() => { lock (Server) return Server.Skip(from).Any(l => l.Contains($"SPAWNED {p.Number}", StringComparison.Ordinal)); }, 40)) throw new StoryException($"{p.Id} does not appear in the street");
        await Task.Delay(1500);
    }
    private static int ServerNow { get { lock (Server) return Server.Count; } }

    private sealed class EsxPlay(bool inventory = true) : IPlay
    {
        private async Task Pages(Person p)
        {
            // Each page says that it is ready when it has loaded.
            await p.Post("esx_multicharacter", "nuiReady", new { });
            await p.Post("esx_identity", "ready", new { });
            if (inventory) await p.Post("esx_inventory", "ready", new { });
        }

        public async Task Create(Person p, string first, string last, bool woman)
        {
            int from = ServerNow;
            await Pages(p);
            await p.Wait("the form of the new character", "SAY esx_identity ", Has("\"enable\":true"), 40);
            string answer = await p.Post("esx_identity", "register", new { firstname = first, lastname = last, dateofbirth = "14/02/1996", sex = woman ? "f" : "m", height = 170 });
            await p.Wait($"the wardrobe, after the form said {answer},", "SAY esx_skin ", Has("skinMenu"), 40);
            await p.Post("esx_skin", "skinMenu:change", new { name = "pants_1", value = 2 });
            await p.Post("esx_skin", "skinMenu:submit", new { });
            await Spawned(p, from);
        }

        public async Task Choose(Person p)
        {
            int from = ServerNow;
            await Pages(p);
            await p.Wait("the list of characters", "SAY esx_multicharacter ", Has("\"show\":true"), 40);
            await p.Post("esx_multicharacter", "SelectCharacter", new { id = 1 });
            string answer = await p.Post("esx_multicharacter", "PlayCharacter", new { id = 1 });
            if (!answer.Contains("true", StringComparison.Ordinal)) throw new StoryException($"{p.Id}: the character cannot be played: {answer}");
            await Spawned(p, from);
        }

        public async Task Pay(Person from, Person to, int amount) => await from.Post("esx_inventory", "giveItem", new { type = "item_account", name = "money", target = to.Number, count = amount });
        public async Task Use(Person p, string item, int slot) => await p.Post("esx_inventory", "useItem", new { type = "item_standard", name = item });
    }

    private sealed class QbPlay : IPlay
    {
        public async Task Create(Person p, string first, string last, bool woman)
        {
            int from = ServerNow;
            await p.Wait("the screen of the characters", "SAY qb-multicharacter ", Has("\"toggle\":true"), 40);
            await p.Post("qb-multicharacter", "setupCharacters", new { });
            await p.Post("qb-multicharacter", "createNewCharacter", new { cid = 1, firstname = first, lastname = last, nationality = "Spain", birthdate = "1996-02-14", gender = woman ? "Female" : "Male" });
            await p.Wait("the choice of the first flat", "SAY qb-spawn ", Has("setupAppartements"), 40);
            await p.Wait("the page of the flats", "SAY qb-spawn ", Has("\"status\":true"), 40);
            await p.Post("qb-spawn", "chooseAppa", new { appType = "apartment1" });
            await Spawned(p, from);
            if (await Until(() => p.Seen("SAY qb-clothing ", Has("\"open\"")) is not null, 25))
            {
                await p.Post("qb-clothing", "updateSkin", new { clothingType = "pants", type = "item", articleNumber = 2 });
                await p.Post("qb-clothing", "saveClothing", new { });
            }
            await p.Post("qb-clothing", "close", new { });
        }

        public async Task Choose(Person p)
        {
            int from = ServerNow;
            await p.Wait("the screen of the characters", "SAY qb-multicharacter ", Has("\"toggle\":true"), 40);
            await p.Post("qb-multicharacter", "setupCharacters", new { });
            string list = p.Seen("SAY qb-multicharacter ", Has("setupCharacters")) ?? throw new StoryException($"{p.Id}: its characters do not arrive");
            using JsonDocument doc = JsonDocument.Parse(list["SAY qb-multicharacter ".Length..]);
            JsonElement mine = doc.RootElement.GetProperty("characters")[0].Clone();
            await p.Post("qb-multicharacter", "cDataPed", new { cData = mine });
            await p.Post("qb-multicharacter", "selectCharacter", new { cData = mine });
            await p.Wait("the choice of the place", "SAY qb-spawn ", Has("setupLocations"), 40);
            await p.Wait("the map of the places", "SAY qb-spawn ", Has("\"status\":true"), 40);
            await p.Post("qb-spawn", "spawnplayer", new { spawnloc = "current", typeLoc = "current" });
            await Spawned(p, from);
        }

        public Task Pay(Person from, Person to, int amount) => from.Tell($"COMMAND /givecash {to.Number} {amount}");
        public async Task Use(Person p, string item, int slot) => await p.Post("qb-inventory", "UseItem", new { item = new { name = item, slot } });
    }
}
