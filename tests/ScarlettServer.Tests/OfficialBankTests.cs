using System.IO;
using System.Text.RegularExpressions;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-bank with the money of Scarlett, with the phone and the contacts that every server has.</summary>
public sealed class OfficialBankTests() : BankRules("scarlett")
{
    [Fact]
    public async Task Cash_GoesToTheBank_AndTheOthers_AreWrittenToo()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        Assert.Contains("deposit:true", await s.State(a, "look"));
        string state = await s.State(a, "deposit", w => w.Map(1).Text("amount").Int(3000));
        Assert.Contains("cash:2000", state);
        Assert.Contains("bank:18000", state);
        Assert.Contains("k:in", state);
        Assert.Equal("deposited|true|3000", await s.Hear(a, "deposited"));
        s.Do($"/pay {a.Number} 2500 shop:car");
        await a.Until(() => s.Log.Any(l => l.Contains("paid\ttrue")), "the other resource could not charge");
        state = await s.State(a, "look");
        Assert.Contains("a:-2500", state);
        Assert.Contains("w:shop:car", state);
        Assert.Equal((0L, 17_500L), await Money(s, "a"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task ItIsAllThere_AfterTheServerRestarts_AndWithTheOrdersOfOtherResources()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string mine = await Number(s, a), theirs = await Number(s, b);
        await s.State(a, "send", To(theirs, 700, "Rent"));
        await s.Server.RestartAsync(s.Listen);
        b = await s.EnterAsync("b", "Bea");
        // The one that is not here cannot receive it, and nobody loses anything.
        Assert.Equal(theirs, await Number(s, b));
        await s.State(b, "send", To(mine, 10));
        await s.Hear(b, "gone");
        a = await s.EnterAsync("a", "Ana", 5);
        Assert.Equal(mine, await Number(s, a));
        string state = await s.State(a, "look");
        Assert.Contains("bank:14300", state);
        Assert.Contains("w:Rent", state);

        // Another resource sends with the same rules.
        s.Do($"/send {a.Number} {b.Number} 300");
        await a.Until(() => s.Log.Any(l => l.Contains("send\ttrue\ttrue")), "another resource cannot send");
        foreach (string amount in new[] { "-5", "0", "1.5", "99999999", "nothing" }) s.Do($"/send {a.Number} {b.Number} {amount}");
        await a.Until(() => s.Log.Count(l => l.Contains("send\ttrue\tfalse")) == 5, $"a wrong amount has to be a no: {string.Join('\n', s.Log.Where(l => l.Contains("send\t")))}");
        Assert.Equal((14_000L, 16_000L), ((await Money(s, "a")).Bank, (await Money(s, "b")).Bank));
        Assert.Empty(s.Complaints);
    }

    /// <summary>So that somebody alone can try it: the bots of the console are people for the phone.</summary>
    [Fact]
    public async Task ABot_IsSomebodyToPay()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        s.Do("/bot foot");
        string state = "";
        for (int i = 0; i < 20 && !state.Contains("Bot"); i++) { await Task.Delay(200); state = await s.State(a, "look"); }
        string who = Regex.Match(state, @"people:\[\{([^}]*)\}").Groups[1].Value;  // the order of what it says is not always the same
        (string bot, string number) = (Regex.Match(who, @"name:(\w+)").Groups[1].Value, Regex.Match(who, @"number:(\d+)").Groups[1].Value);
        Assert.True(bot.Contains("Bot") && number.Length == 7 && who.Contains("near:true"), state);
        state = await s.State(a, "send", To(number, 100, "Coffee"));
        Assert.Contains("bank:14900", state);
        Assert.Contains("w:Coffee", state);
        Assert.Equal($"sent|true|100|{bot}", await s.Hear(a, "sent"));
        s.Do("/bot clear");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheOwner_SetsTheLimits_AndTurnsItOff()
    {
        await using OfficialScript s = Open("Config = { language = 'auto', least = 100, most = 200, deposit = false, movements = 3 }");
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string to = await Number(s, b);
        await s.State(a, "send", To(to, 99));
        Assert.Equal("bad_amount|false|100|200", await s.Hear(a, "bad_amount"));
        await s.State(a, "send", To(to, 201), wait: Pause);
        await s.State(a, "deposit", w => w.Map(1).Text("amount").Int(5), wait: Pause);
        await s.Hear(a, "deposit_off");
        for (int i = 0; i < 4; i++) await s.State(a, "send", To(to, 100 + i), wait: Pause);
        string state = await s.State(a, "look");
        Assert.Equal(3, state.Split("n:Bea").Length - 1);
        Assert.Equal(15_000 - 406, (await Money(s, "a")).Bank);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task AtACashMachine_MoneyIsTakenOut_AndNowhereElse()
    {
        await using OfficialScript s = Open("Config = { language = 'auto', least = 1, most = 1000000, deposit = false, movements = 10 }");
        ScriptClient a = await s.EnterAsync("a", "Ana");
        Action<MpWriter> Of(int amount) => w => w.Map(1).Text("amount").Int(amount);
        Assert.Contains("machine:false", await s.State(a, "look"));
        await s.State(a, "withdraw", Of(100), wait: Pause);
        await s.Hear(a, "no_machine");

        a.Emit("scarlett-bank:machine", new MpWriter().Array(0));
        await a.Until(() => a.Got.Any(m => m.Name == "scarlett-bank:machine"), "the page does not open");
        Assert.Contains("machine:true", await s.State(a, "look"));
        string state = await s.State(a, "withdraw", Of(2000), wait: Pause);
        Assert.Contains("cash:7000", state);
        Assert.Contains("bank:13000", state);
        Assert.Contains("k:out", state);
        foreach (int wrong in new[] { 0, -5, 13_001 }) await s.State(a, "withdraw", Of(wrong), wait: Pause);
        await s.State(a, "deposit", Of(500), wait: Pause);  // here it can, although the phone may not
        Assert.Equal((6500L, 13_500L), await Money(s, "a"));

        uint sequence = 5000;
        a.Extra = () => [(UdpTestServer.Movement("a", ++sequence, 30, 0), false)];
        await a.Quiet(400);
        await s.State(a, "withdraw", Of(100), wait: Pause);
        Assert.Equal((6500L, 13_500L), await Money(s, "a"));
        Assert.Empty(s.Complaints);
    }

    /// <summary>They come with the server, and they go with the phone: without it there is nowhere to open them.</summary>
    [Fact]
    public async Task ThePhone_HasThemInEveryServer()
    {
        var log = new List<string>();
        await using var srv = new UdpTestServer(c => c.BaseResources = "", host => host.Log += line => { lock (log) log.Add(line); });
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        bool Runs(string id) => srv.Host.Resources.IsRunning(id) && srv.Host.Resources.IsBase(id);
        foreach (string id in new[] { "scarlett-phone", "scarlett-bank", "scarlett-contacts" }) Assert.True(Runs(id), id);
        void Do(string line) => Assert.True(ScarlettServer.Services.ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config), line);
        Do("/base scarlett-bank off");
        await a.Until(() => !Runs("scarlett-bank") && Runs("scarlett-phone") && Runs("scarlett-contacts"), "only the bank goes");
        Do("/base scarlett-bank on");
        Assert.True(Runs("scarlett-loadscreen"));
        Do("/base scarlett-phone off");
        await a.Until(() => !Runs("scarlett-bank") && !Runs("scarlett-phone") && !Runs("scarlett-contacts"), "the applications stay without their phone");
        Assert.True(Runs("scarlett-loadscreen"));  // it has nothing to do with it
        Do("/base scarlett-phone on");
        await a.Until(() => Runs("scarlett-bank") && Runs("scarlett-phone") && Runs("scarlett-contacts"), "and with it they come back");
        Do("/base off");
        await a.Until(() => !Runs("scarlett-phone"), "all of them off");
        Do("/base on");
        await a.Until(() => Runs("scarlett-bank") && Runs("scarlett-contacts"), "all of them on");
        lock (log) Assert.DoesNotContain(log, l => l.Contains("it needs"));  // each one starts after the ones that it needs
    }

    /// <summary>The applications carry a copy of the kit. A change goes to all of them.</summary>
    [Fact]
    public void TheKit_IsTheSameInAllOfThem()
    {
        string bazaar = Path.Combine(OfficialScript.Repo, "bazaar");
        foreach (string file in new[] { "kit.lua", "kit_server.lua", "html/kit.js", "html/kit.css", "html/kit.woff2" })
        {
            string[] copies = [.. Directory.GetDirectories(bazaar).Select(d => Path.Combine(d, file)).Where(File.Exists)];
            Assert.True(copies.Length >= 2, file);
            foreach (string copy in copies) Assert.True(File.ReadAllBytes(copies[0]).AsSpan().SequenceEqual(File.ReadAllBytes(copy)), $"{copy} is not {copies[0]}");
        }
        // What others wrote is only a text. No page may make HTML of anything that it receives.
        foreach (string page in Directory.GetFiles(bazaar, "*.js", SearchOption.AllDirectories).Where(f => File.Exists(Path.Combine(Path.GetDirectoryName(f)!, "kit.js"))))
            foreach (string line in File.ReadAllLines(page).Where(l => l.Contains("innerHTML") || l.Contains("insertAdjacentHTML") || l.Contains("outerHTML") || l.Contains("document.write")))
                Assert.True(line.TrimStart().StartsWith("//") || (line.Contains("insertAdjacentHTML('afterbegin', '<main") && !line.Contains('+') && !line.Contains("${")), $"{page}: {line}");
    }
}
