using System.Text.Encodings.Web;
using System.Text.Json;
using ScarlettServer.Services;

namespace ScarlettServer.Tests;

/// <summary>
/// The same with the resources that most servers add on top: ox_lib, ox_inventory, ox_target and pma-voice, as their authors publish them, over ESX.
/// host story &lt;client.exe&gt; &lt;temporary folder&gt; &lt;result.json&gt; ox &lt;folder of resources&gt;
/// </summary>
internal static partial class FrameworkStory
{
    private static async Task<int> RunOxAsync(string exe, string temp, string result, string root)
    {
        void Hear(ServerApiHost host) => host.Log += line => { lock (Server) Server.Add(line); };
        await using var srv = new UdpTestServer(c => { c.MaxPlayers = 8; c.BaseResources = ""; c.ResourceWeb = false; }, host =>
        {
            Hear(host);
            CopyAll(root, host.Resources.DirectoryPath);
            string story = Path.Combine(host.Resources.DirectoryPath, "story");
            Directory.CreateDirectory(story);
            foreach ((string from, string to) in new[] { ("ox.lua", "server.lua"), ("ox_client.lua", "client.lua") }) File.Copy(Path.Combine(AppContext.BaseDirectory, "story", from), Path.Combine(story, to));
            File.WriteAllText(Path.Combine(story, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta5'\nshared_script '@ox_lib/init.lua'\nserver_script 'server.lua'\nclient_script 'client.lua'\ndependencies { 'es_extended', 'ox_inventory', 'ox_target', 'pma-voice' }\n");
        });
        string[] mine = [.. Directory.EnumerateFiles(root, "fxmanifest.lua", SearchOption.AllDirectories).Select(f => Path.GetFileName(Path.GetDirectoryName(f)!).ToLowerInvariant()).Distinct().Order(), "story"];
        await Until(() => mine.All(srv.Host.Resources.IsRunning), 40);
        await Task.Delay(4000);
        string[] off = [.. mine.Where(n => !srv.Host.Resources.IsRunning(n))];
        Check("every resource starts in the server", off.Length == 0, off.Length == 0 ? $"{mine.Length}" : string.Join(" ", off));

        await using var ana = new Person(srv, exe, temp, "ana", "Ana");
        await using var bea = new Person(srv, exe, temp, "bea", "Bea");
        var play = new EsxPlay(inventory: false);
        const string Bag = "ox_inventory";
        void Say(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
        async Task<string> Told(string line, string start)
        {
            int from = ServerNow;
            Say(line);
            string? said = null;
            await Until(() => { lock (Server) said = Server.Skip(from).FirstOrDefault(l => l.Contains(start, StringComparison.Ordinal)); return said is not null; }, 8);
            return said is null ? "nothing" : said[(said.IndexOf(start, StringComparison.Ordinal) + start.Length)..].Trim().Replace('\t', ' ');
        }
        async Task<string> Try(Person p, string what, Func<Task>? meanwhile = null, string? name = null)
        {
            int from = p.Now;
            string start = $"SAID story TRY {name ?? what.Split(' ')[0]}";
            await p.Tell("COMMAND /oxtry " + what);
            if (meanwhile is not null) await meanwhile();
            await Until(() => p.Seen(start, from: from) is not null, 12);
            return p.Seen(start, from: from)?[start.Length..].Trim().Replace('\t', ' ') ?? "nothing";
        }
        try
        {
            await Task.WhenAll(ana.EnterAsync(), bea.EnterAsync());
            Check("both enter, and every client script runs", ana.Entered && bea.Entered, $"{ana.Running} resources");
            await Task.WhenAll(play.Create(ana, "Ana", "Prado", woman: true), play.Create(bea, "Bea", "Soto", woman: true));
            Sheet a = await SheetOf(srv, ana);
            Check("each one has the character that it wrote", a.Name == "Ana Prado" && (await SheetOf(srv, bea)).Name == "Bea Soto", Tell(a));
            foreach (Person p in new[] { ana, bea }) { await p.Post("ox_lib", "init", new { }, optional: true); await p.Post(Bag, "uiLoaded", new { }); }

            // The library.
            string said = await Try(ana, "callback");
            Check("ox_lib: the game asks the server", said == $"42 {ana.Number}", said);
            said = await Told($"/ox ask {bea.Number}", "OX ask");
            Check("ox_lib: the server asks a game", said == $"21 {bea.Number}", said);
            Say($"/ox notify {ana.Number}");
            Check("ox_lib: a notice of the server reaches the page", await Until(() => ana.Seen("SAY ox_lib ", Has("From the server")) is not null, 6));
            said = await Try(ana, "dialog", async () => { await ana.Wait("the dialog", "SAY ox_lib ", Has("openDialog")); await ana.Post("ox_lib", "inputData", new object[] { "Ana", 30 }); });
            Check("ox_lib: a dialog gives what was written", said == "Ana 30", said);
            said = await Try(ana, "menu", async () => { await ana.Wait("the menu", "SAY ox_lib ", Has("showContext")); await ana.Post("ox_lib", "clickContext", 0); });
            Check("ox_lib: a menu runs what was chosen", said == "one", said);
            said = await Try(ana, "progress", async () => { await ana.Wait("the bar", "SAY ox_lib ", Has("\"progress\"")); await Task.Delay(400); await ana.Post("ox_lib", "progressComplete", new { }); });
            Check("ox_lib: a bar ends", said == "true", said);
            await ana.Tell("PLACE 10 10 5");
            await Task.Delay(700);
            said = await Try(ana, "zone");
            await ana.Tell("PLACE 40 10 5");
            bool inside = await Until(() => ana.Seen("SAID story TRY zone", Has("in")) is not null && ana.Seen("SAID story TRY poly", Has("in")) is not null, 6);
            await ana.Tell("PLACE 10 10 5");
            Check("ox_lib: a zone says who comes in and who goes out", inside && await Until(() => ana.Seen("SAID story TRY zone", Has("out")) is not null, 6), said);

            // The inventory.
            said = await Told($"/ox give {ana.Number} water 3", "OX give");
            a = await SheetOf(srv, ana);
            Check("ox_inventory: a thing is given", a.Items?.GetValueOrDefault("water") == 3, $"{said} / {a.Place}");
            await ana.Tell("COMMAND /+inv");
            await ana.Wait("its page", "SAY ox_inventory ", Has("setupInventory"));
            string page = ana.Seen("SAY ox_inventory ", Has("setupInventory"))!;
            Check("ox_inventory: the page shows what there is", page.Contains("\"water\"", StringComparison.Ordinal), page[..Math.Min(160, page.Length)]);
            int slot = SlotOf(a, "water");
            await ana.Post(Bag, "swapItems", new { fromSlot = slot, toSlot = 9, fromType = "player", toType = "player", count = 2 });
            await Until(async () => (a = await SheetOf(srv, ana)).Place!.Contains("9=water", StringComparison.Ordinal), 6);
            Check("ox_inventory: a pile is divided by hand", a.Place!.Contains("9=water", StringComparison.Ordinal) && a.Items?.GetValueOrDefault("water") == 3, a.Place);
            await ana.Post(Bag, "swapItems", new { fromSlot = 9, toSlot = 1, fromType = "player", toType = "newdrop", count = 1 });
            await Until(async () => (a = await SheetOf(srv, ana)).Items?.GetValueOrDefault("water") == 2, 6);
            await bea.Wait("what the other one dropped", "SAID story TRY drop");
            string drop = bea.Seen("SAID story TRY drop")!.Split('\t')[^1].Trim();
            await bea.Tell("PLACE 10.5 10 5");
            await Task.Delay(1000);
            said = await Try(bea, "open " + drop);
            await bea.Post(Bag, "swapItems", new { fromSlot = 1, toSlot = 1, fromType = "drop", toType = "player", count = 1 });
            Sheet b = await SheetOf(srv, bea);
            Check("ox_inventory: a thing is dropped, and the other one takes it", a.Items?.GetValueOrDefault("water") == 2 && b.Items?.GetValueOrDefault("water") == 1, $"{said} / {a.Place} / {b.Place}");
            await bea.Post(Bag, "exit", new { });
            await ana.Post(Bag, "exit", new { });
            await Task.Delay(500);
            int drink = SlotOf(a, "water");
            int before = ana.Now;
            Task<string> drunk = ana.Post(Bag, "useItem", drink);  // its page is answered when it ends
            await Until(() => ana.Seen("SAY ox_lib ", Has("\"progress\""), before) is not null, 6);
            await Task.Delay(3000);
            await ana.Post("ox_lib", "progressComplete", new { });
            await drunk;
            await Until(async () => (a = await SheetOf(srv, ana)).Items?.GetValueOrDefault("water") == 1, 10);
            Check("ox_inventory: drinking spends one", a.Items?.GetValueOrDefault("water") == 1, a.Place!);
            said = await Try(ana, "stash");
            await ana.Post(Bag, "swapItems", new { fromSlot = SlotOf(a, "water"), toSlot = 1, fromType = "player", toType = "stash", count = 1 });
            await Until(async () => (a = await SheetOf(srv, ana)).Items?.GetValueOrDefault("water") is null or 0, 6);
            string kept = await Told("/ox count water", "OX count");
            Check("ox_inventory: a chest keeps what is put in it", a.Items?.GetValueOrDefault("water") is null or 0 && kept.StartsWith('1'), $"{said} / {kept}");
            await ana.Post(Bag, "exit", new { });
            await Told($"/ox give {ana.Number} bandage 2", "OX give");
            a = await SheetOf(srv, ana);
            await Until(async () => (said = await Try(ana, "search bandage")) == "2", 8);
            Check("ox_inventory: the game knows what it has", said == "2", said);
            Say($"/giveaccountmoney {ana.Number} money 300");
            await Until(async () => (a = await SheetOf(srv, ana)).Items?.GetValueOrDefault("money") == a.Cash && a.Cash >= 300, 6);
            Check("ox_inventory: the cash of ESX is a thing of the inventory", a.Cash >= 300 && a.Items?.GetValueOrDefault("money") == a.Cash, $"{a.Cash}");

            // Looking at things, and the voice.
            said = await Try(ana, "target");
            Check("ox_target: it takes zones and options", said == "true", said);
            await ana.Tell("COMMAND /oxtry radio 5 7");
            await bea.Tell("COMMAND /oxtry radio 5 0");
            string wanted = $"5 7 {Math.Min(ana.Number, bea.Number)}+{Math.Max(ana.Number, bea.Number)}";
            await Until(async () => (said = await Told($"/ox voice {ana.Number} 5", "OX voice")) == wanted, 8);
            Check("pma-voice: both are on the same radio, and one on a call", said == wanted, said);

            await ana.LeaveAsync();
            await bea.LeaveAsync();
            await Task.Delay(2500);
            Say("/ox count water");
            await Task.Delay(500);
            await srv.RestartAsync(Hear);
            await Until(() => mine.All(srv.Host.Resources.IsRunning), 40);
            await Task.Delay(4000);
            await ana.EnterAsync();
            await play.Choose(ana);
            Sheet back = await SheetOf(srv, ana);
            kept = await Told("/ox count water", "OX count");
            Check("the server restarts and everything is where it was", Same(a, back) && a.Place == back.Place && kept.StartsWith('1'), $"{Tell(back)} / {back.Place} / {kept}");
            await ana.LeaveAsync();
        }
        catch (Exception ex) when (ex is StoryException or HttpRequestException or JsonException or IOException or InvalidOperationException) { Check(ex is StoryException ? ex.Message : ex.ToString(), false); }
        return await FinishAsync("ox", result, mine, off, ana, bea);
    }

    private static int SlotOf(Sheet s, string item) => s.Place?.Split(' ').Select(p => p.Split('=')).Where(p => p.Length == 2 && p[1] == item).Select(p => int.Parse(p[0])).FirstOrDefault() ?? 0;
}
