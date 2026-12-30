using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-bank, with the phone and the contacts that every server has.</summary>
public sealed class OfficialBankTests
{
    private const int Pause = 420;  // what the server waits between two orders of the same player

    internal static OfficialScript Open(string? config = null) => new("scarlett-bank", c => c.BaseResources = "", host =>
    {
        if (config is not null) File.WriteAllText(Path.Combine(host.Resources.DirectoryPath, "scarlett-bank", "config.lua"), config);
        string other = Path.Combine(host.Resources.DirectoryPath, "shop");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
        File.WriteAllText(Path.Combine(other, "s.lua"), """
            RegisterCommand('pay', function(_, a) print('paid', TakePlayerMoney(tonumber(a[1]), tonumber(a[2]), a[3])) end)
            RegisterCommand('number', function(_, a) print('number', a[1], exports['scarlett-phone']:GetNumber(tonumber(a[1])), exports['scarlett-phone']:GetMoney(tonumber(a[1]))) end)
            RegisterCommand('send', function(_, a) print('send', pcall(function() return exports['scarlett-phone']:SendMoney(tonumber(a[1]), tonumber(a[2]), tonumber(a[3]), 'x') end)) end)
            """);
    });

    private static (long Cash, long Bank) Money(OfficialScript s, string id) => s.Server.Host.Players.GetById(id)!.Stats is var m ? (m.Money, m.Bank) : default;
    private static long All(OfficialScript s, params string[] ids) => ids.Sum(id => Money(s, id).Cash + Money(s, id).Bank);

    /// <summary>The number of the phone of this player, and not the ones of the lists that come with it.</summary>
    internal static async Task<string> Number(OfficialScript s, ScriptClient c)
    {
        string state = (await s.State(c, "look"))[2..^2], before;
        do { before = state; state = System.Text.RegularExpressions.Regex.Replace(state, @"\[[^\[\]]*\]|\{[^{}]*\}", ""); } while (state != before);
        return System.Text.RegularExpressions.Regex.Match(state, @"(?:^|,)number:(\d+)").Groups[1].Value;
    }

    private static Action<MpWriter> To(string number, long amount, string why = "") => w => w.Map(3).Text("to").Text(number).Text("amount").Int(amount).Text("why").Text(why);

    [Fact]
    public async Task Sending_MovesItOnce_AndBothSeeIt()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string mine = await Number(s, a), theirs = await Number(s, b);
        Assert.Matches("^[2-9][0-9]{6}$", mine);
        Assert.NotEqual(mine, theirs);
        string look = await s.State(a, "look");
        Assert.Contains("bank:15000", look);
        Assert.Contains("cash:5000", look);
        Assert.Contains("name:Bea", look);
        Assert.Contains("near:true", look);

        int before = b.Got.Count;
        string after = await s.State(a, "send", To(theirs, 250, "Dinner"));
        Assert.Contains("bank:14750", after);
        Assert.Contains("a:-250", after);
        Assert.Contains("n:Bea", after);
        Assert.Contains("w:Dinner", after);
        Assert.Equal("sent|true|250|Bea", await s.Hear(a, "sent"));
        Assert.Equal("got|true|250|Ana", await s.Hear(b, "got", before));
        Assert.Contains("bank:15250", await s.Event(b, "page:state", before));
        Assert.Equal(((5000L, 14750L), (5000L, 15250L)), (Money(s, "a"), Money(s, "b")));
        string got = await s.State(b, "look");
        Assert.Contains("a:250", got);
        Assert.Contains("n:Ana", got);
        Assert.Single(got.Split("w:Dinner")[1..]);
        Assert.Empty(s.Complaints);
    }

    /// <summary>A click that arrives twice, or that somebody repeats on purpose, pays once. Two in a hurry, too.</summary>
    [Fact]
    public async Task TheSameRequest_PaysOnce()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string to = await Number(s, b);
        for (int i = 0; i < 3; i++) s.Order(a, "send", To(to, 100), "the-same-one");
        await s.Hear(a, "sent");
        await a.Quiet(200);
        Assert.Equal(14900, Money(s, "a").Bank);
        Assert.Contains("bank:14900", await s.State(a, "send", To(to, 100), "the-same-one", wait: Pause));  // later, too: the page only sees how it is
        Assert.Equal(14900, Money(s, "a").Bank);

        int before = a.Got.Count;
        await Task.Delay(Pause);
        s.Order(a, "send", To(to, 100));
        s.Order(a, "send", To(to, 100));
        await s.Hear(a, "later", before);
        Assert.Equal(14800, Money(s, "a").Bank);

        // What could not be done is not a request already done: with money it works.
        await s.State(a, "send", To(to, 999_999), "try-it", wait: Pause);
        await s.Hear(a, "poor", before);
        await s.State(a, "send", To(to, 50), "try-it", wait: Pause);
        Assert.Equal(14750, Money(s, "a").Bank);
        Assert.Equal(40_000, All(s, "a", "b"));
        Assert.Empty(s.Complaints);
    }

    /// <summary>Whoever writes their own events gets nothing out of it, and nothing breaks.</summary>
    [Fact]
    public async Task WhatAPageInvents_MovesNothing()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string to = await Number(s, b), mine = await Number(s, a);
        Action<MpWriter> With(Action<MpWriter> amount) => w => { w.Map(2).Text("to").Text(to).Text("amount"); amount(w); };
        Action<MpWriter>[] amounts =
        [
            w => w.Int(0), w => w.Int(-1), w => w.Int(-250), w => w.Int(long.MinValue), w => w.Int(long.MaxValue), w => w.Int(1_000_001), w => w.Int(15_001),
            w => w.Number(1.5), w => w.Number(double.NaN), w => w.Number(double.PositiveInfinity), w => w.Number(double.NegativeInfinity), w => w.Number(1e300), w => w.Number(-0.0),
            w => w.Text("-5"), w => w.Text("all"), w => w.Text(""), w => w.Text("0x-1"), w => w.Bool(true), w => w.Map(0), w => w.Array(1).Int(5), w => w.Raw(MpWriter.Nil),
        ];
        foreach (Action<MpWriter> amount in amounts) await s.State(a, "send", With(amount), wait: Pause);
        Assert.Equal((15_000L, 15_000L), (Money(s, "a").Bank, Money(s, "b").Bank));

        Action<MpWriter>[] whom =
        [
            To(mine, 10), To("0000000", 10), To("", 10), To(new string('5', 4000), 10), To("b", 10), To(b.Number.ToString(), 10), w => w.Map(1).Text("amount").Int(10),
            w => w.Map(2).Text("to").Int(long.Parse(to)).Text("amount").Int(10), w => w.Map(2).Text("to").Array(1).Text(to).Text("amount").Int(10), w => w.Array(0), w => w.Text("send"), w => w.Raw(MpWriter.Nil),
        ];
        foreach (Action<MpWriter> about in whom) await s.State(a, "send", about, wait: Pause);
        foreach (Action<MpWriter> amount in amounts.Take(20)) await s.State(a, "deposit", w => { w.Map(1).Text("amount"); amount(w); }, wait: Pause);
        await s.State(a, "deposit", w => w.Map(1).Text("amount").Int(5001), wait: Pause);
        Assert.Equal(((5000L, 15_000L), (5000L, 15_000L)), (Money(s, "a"), Money(s, "b")));

        // Without a mark, with a strange one, or with an order that does not exist, there is no answer at all.
        await Task.Delay(Pause);
        int before = a.Got.Count;
        a.Emit("scarlett-bank:page:order", new MpWriter().Array(2).Text("send").Map(2).Text("to").Text(to).Text("amount").Int(10));
        s.Order(a, "send", To(to, 10), "x");
        s.Order(a, "send", To(to, 10), new string('m', 500));
        s.Order(a, "state");
        a.Emit("scarlett-bank:page:order", new MpWriter().Array(0));
        a.Emit("scarlett-bank:page:order", new MpWriter().Array(1).Array(0));
        a.Emit("scarlett:moneyMoved", new MpWriter().Array(6).Int(b.Number).Int(0).Int(5000).Text("forged").Text("x").Raw(MpWriter.Nil));
        await a.Quiet();
        Assert.DoesNotContain(a.Got.Skip(before), m => m.Kind == ScriptMessageKind.Event && m.Name.StartsWith("scarlett-bank"));
        Assert.DoesNotContain("forged", await s.State(b, "look"));
        Assert.Equal(((5000L, 15_000L), (5000L, 15_000L)), (Money(s, "a"), Money(s, "b")));
        Assert.Empty(s.Complaints);
    }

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
        Assert.Equal((0L, 17_500L), Money(s, "a"));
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
        Assert.Equal((14_000L, 16_000L), (Money(s, "a").Bank, Money(s, "b").Bank));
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
        Assert.Equal(15_000 - 406, Money(s, "a").Bank);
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
        Do("/base scarlett-phone off");
        await a.Until(() => !Runs("scarlett-bank") && !Runs("scarlett-phone") && !Runs("scarlett-contacts"), "the applications stay without their phone");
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
        foreach (string file in new[] { "kit.lua", "kit_server.lua", "html/kit.js", "html/kit.css" })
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
