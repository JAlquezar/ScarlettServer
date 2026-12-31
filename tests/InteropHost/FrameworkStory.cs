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
    private sealed record Sheet(string? Id, string? Name, string? Job, int Grade, long Cash, long Bank, Dictionary<string, int>? Items, int? Slot);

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
        I18n.Apply("en");
        (string exe, string temp, string result, string kind, string root) = (args[0], args[1], args[2], args[3], args[4]);
        bool esx = kind == "esx";
        void Hear(ServerApiHost host) => host.Log += line => { lock (Server) Server.Add(line); };
        await using var srv = new UdpTestServer(c =>
        {
            c.MaxPlayers = 8;
            c.BaseResources = "";  // as it comes: with the chat, the phone and the bank of Scarlett
            c.ResourceWeb = false;
        }, host =>
        {
            Hear(host);
            CopyAll(root, host.Resources.DirectoryPath);
            string story = Path.Combine(host.Resources.DirectoryPath, "story");
            Directory.CreateDirectory(story);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "story", kind + ".lua"), Path.Combine(story, "server.lua"));
            File.WriteAllText(Path.Combine(story, "fxmanifest.lua"), $"fx_version 'cerulean'\ngame 'gta5'\nserver_script 'server.lua'\ndependency '{(esx ? "es_extended" : "qb-core")}'\n");
        });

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

            // Its pay arrives by itself after some minutes, and the clock of the scripts is put forward.
            long before = a.Bank;
            for (int i = 0; i < 4 && a.Bank == before; i++) { srv.Host.ScriptWorld!.Skip(TimeSpan.FromMinutes(esx ? 7.1 : 10.1)); await Task.Delay(1500); a = await SheetOf(srv, ana); }
            Check("the pay arrives", a.Bank > before, $"{before} -> {a.Bank}");

            ConsoleCommandProcessor.TryExecute(esx ? $"/giveaccountmoney {ana.Number} money 300" : $"/givemoney {ana.Number} cash 300", srv.Host, srv.Config);
            await Task.Delay(400);
            (a, b) = (await SheetOf(srv, ana), await SheetOf(srv, bea));
            (long cashA, long cashB) = (a.Cash, b.Cash);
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

            await ana.LeaveAsync();
            await Task.Delay(2500);
            await ana.EnterAsync();
            await play.Choose(ana);
            Sheet back = await SheetOf(srv, ana);
            Check("it leaves, comes back and is who it was", Same(a, back), Tell(back));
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
            await ana.LeaveAsync();
            await bea.LeaveAsync();
        }
        catch (Exception ex) when (ex is StoryException or HttpRequestException or JsonException or IOException or InvalidOperationException) { Check(ex is StoryException ? ex.Message : ex.ToString(), false); }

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
        public async Task<string> Post(string resource, string what, object body, double seconds = 20)
        {
            int from = Now;
            await Tell($"CALL {resource} {what} {JsonSerializer.Serialize(body)}");
            string? called = null;
            await Until(() => (called = Seen("CALLED ", from: from)) is not null, 5);
            string mark = $"ANSWER {called?[7..]} ";
            string? answer = null;
            if (!await Until(() => (answer = Seen(mark, from: from)) is not null, seconds)) throw new StoryException($"{id}: the page of {resource} asks for {what} and nobody answers");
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

    private sealed class EsxPlay : IPlay
    {
        private static async Task Pages(Person p)
        {
            // Each page says that it is ready when it has loaded.
            await p.Post("esx_multicharacter", "nuiReady", new { });
            await p.Post("esx_identity", "ready", new { });
            await p.Post("esx_inventory", "ready", new { });
        }

        public async Task Create(Person p, string first, string last, bool woman)
        {
            int from = ServerNow;
            await Pages(p);
            await p.Wait("the form of the new character", "SAY esx_identity ", Has("\"enable\":true"), 40);
            string answer = await p.Post("esx_identity", "register", new { firstname = first, lastname = last, dateofbirth = "14/02/1996", sex = woman ? "f" : "m", height = 170 });
            await p.Wait($"the wardrobe, after the form said {answer},", "SAY esx_skin ", Has("skinMenu"), 40);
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
            await p.Post("qb-spawn", "chooseAppa", new { appType = "apartment1" });
            await Spawned(p, from);
            if (await Until(() => p.Seen("SAY qb-clothing ", Has("\"open\"")) is not null, 25)) await p.Post("qb-clothing", "saveClothing", new { });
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
