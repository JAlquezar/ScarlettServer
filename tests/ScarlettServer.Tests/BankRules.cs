using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What bazaar/scarlett-bank has to do with any money: the one of Scarlett, the one of ESX and the one of QBCore. The same test for the three.</summary>
public abstract class BankRules(string place)
{
    protected const int Pause = 420;  // what the server waits between two orders of the same player
    protected readonly string _place = place;

    private string Ana => _place == "scarlett" ? "Ana" : "Ana Prado";
    private string Bea => _place == "scarlett" ? "Bea" : "Bea Prado";

    internal static OfficialScript Open(string? config = null, string place = "scarlett") => new("scarlett-bank", c => c.BaseResources = "", host =>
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
        if (place == "scarlett") return;
        string framework = Path.Combine(host.Resources.DirectoryPath, PretendFrameworks.IdOf(place));
        Directory.CreateDirectory(framework);
        File.WriteAllText(Path.Combine(framework, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta5'\nserver_script 's.lua'");
        File.WriteAllText(Path.Combine(framework, "s.lua"), PretendFrameworks.Script(place));
    });

    /// <summary>What the place itself says that they have, and not what the page shows.</summary>
    private protected async Task<(long Cash, long Bank)> Money(OfficialScript s, string id)
    {
        if (_place == "scarlett") return Scarlett(s, id);
        int player = (int)await s.Server.Host.ScriptWorld!.Ask(() => s.Server.Host.ScriptWorld!.NumberOf(id)), before = s.Log.Length;
        s.Do($"/has {player}");
        string mark = $"HAS\t{player}\t";
        await UdpTestServer.WaitUntil(() => s.Log.Skip(before).Any(l => l.Contains(mark)));
        string line = s.Log.Skip(before).First(l => l.Contains(mark));
        long[] has = [.. line[(line.IndexOf(mark, StringComparison.Ordinal) + mark.Length)..].Trim().Split('\t').Select(long.Parse)];
        return (has[0], has[1]);
    }

    private static (long Cash, long Bank) Scarlett(OfficialScript s, string id) => s.Server.Host.Players.GetById(id)!.Stats is var m ? (m.Money, m.Bank) : default;

    private protected async Task<long> All(OfficialScript s, params string[] ids)
    {
        long all = 0;
        foreach (string id in ids) all += await Money(s, id) is var m ? m.Cash + m.Bank : 0;
        return all;
    }

    /// <summary>With a framework, the money that the server itself keeps is not touched.</summary>
    private protected void OnlyThatMoney(OfficialScript s)
    {
        if (_place != "scarlett") foreach (string id in new[] { "a", "b" }) Assert.Equal((5000L, 15_000L), Scarlett(s, id));
    }

    /// <summary>The number of the phone of this player, and not the ones of the lists that come with it.</summary>
    internal static async Task<string> Number(OfficialScript s, ScriptClient c)
    {
        string state = (await s.State(c, "look"))[2..^2], before;
        do { before = state; state = System.Text.RegularExpressions.Regex.Replace(state, @"\[[^\[\]]*\]|\{[^{}]*\}", ""); } while (state != before);
        return System.Text.RegularExpressions.Regex.Match(state, @"(?:^|,)number:(\d+)").Groups[1].Value;
    }

    protected static Action<MpWriter> To(string number, long amount, string why = "") => w => w.Map(3).Text("to").Text(number).Text("amount").Int(amount).Text("why").Text(why);

    [Fact]
    public async Task Sending_MovesItOnce_AndBothSeeIt()
    {
        await using OfficialScript s = Open(place: _place);
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string mine = await Number(s, a), theirs = await Number(s, b);
        Assert.Matches(_place == "qbcore" ? "^51[0-9]{8}$" : "^[2-9][0-9]{6}$", mine);  // QBCore gives its own to each character
        Assert.NotEqual(mine, theirs);
        string look = await s.State(a, "look");
        Assert.Contains("bank:15000", look);
        Assert.Contains("cash:5000", look);
        Assert.Contains("name:" + Bea, look);
        Assert.Contains("near:true", look);

        int before = b.Got.Count;
        string after = await s.State(a, "send", To(theirs, 250, "Dinner"));
        Assert.Contains("bank:14750", after);
        Assert.Contains("a:-250", after);
        Assert.Contains("b:14750", after);  // what is left, to draw how it has changed
        Assert.Contains("n:" + Bea, after);
        Assert.Contains("w:Dinner", after);
        Assert.Equal("sent|true|250|" + Bea, await s.Hear(a, "sent"));
        Assert.Equal("got|true|250|" + Ana, await s.Hear(b, "got", before));
        Assert.Contains("bank:15250", await s.Event(b, "page:state", before));
        Assert.Equal(((5000L, 14750L), (5000L, 15250L)), (await Money(s, "a"), await Money(s, "b")));
        string got = await s.State(b, "look");
        Assert.Contains("a:250", got);
        Assert.Contains("n:" + Ana, got);
        Assert.Single(got.Split("w:Dinner")[1..]);
        OnlyThatMoney(s);
        Assert.Empty(s.Complaints);
    }

    /// <summary>A click that arrives twice, or that somebody repeats on purpose, pays once. Two in a hurry, too.</summary>
    [Fact]
    public async Task TheSameRequest_PaysOnce()
    {
        await using OfficialScript s = Open(place: _place);
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string to = await Number(s, b);
        for (int i = 0; i < 3; i++) s.Order(a, "send", To(to, 100), "the-same-one");
        await s.Hear(a, "sent");
        await a.Quiet(200);
        Assert.Equal(14900, (await Money(s, "a")).Bank);
        Assert.Contains("bank:14900", await s.State(a, "send", To(to, 100), "the-same-one", wait: Pause));  // later, too: the page only sees how it is
        Assert.Equal(14900, (await Money(s, "a")).Bank);

        int before = a.Got.Count;
        await Task.Delay(Pause);
        s.Order(a, "send", To(to, 100));
        s.Order(a, "send", To(to, 100));
        await s.Hear(a, "later", before);
        Assert.Equal(14800, (await Money(s, "a")).Bank);

        // What could not be done is not a request already done: with money it works.
        await s.State(a, "send", To(to, 999_999), "try-it", wait: Pause);
        await s.Hear(a, "poor", before);
        await s.State(a, "send", To(to, 50), "try-it", wait: Pause);
        Assert.Equal(14750, (await Money(s, "a")).Bank);
        Assert.Equal(40_000, await All(s, "a", "b"));
        OnlyThatMoney(s);
        Assert.Empty(s.Complaints);
    }

    /// <summary>Whoever writes their own events gets nothing out of it, and nothing breaks.</summary>
    [Fact]
    public async Task WhatAPageInvents_MovesNothing()
    {
        await using OfficialScript s = Open(place: _place);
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
        Assert.Equal((15_000L, 15_000L), ((await Money(s, "a")).Bank, (await Money(s, "b")).Bank));

        Action<MpWriter>[] whom =
        [
            To(mine, 10), To("0000000", 10), To("", 10), To(new string('5', 4000), 10), To("b", 10), To(b.Number.ToString(), 10), w => w.Map(1).Text("amount").Int(10),
            w => w.Map(2).Text("to").Int(long.Parse(to)).Text("amount").Int(10), w => w.Map(2).Text("to").Array(1).Text(to).Text("amount").Int(10), w => w.Array(0), w => w.Text("send"), w => w.Raw(MpWriter.Nil),
        ];
        foreach (Action<MpWriter> about in whom) await s.State(a, "send", about, wait: Pause);
        foreach (Action<MpWriter> amount in amounts.Take(20)) await s.State(a, "deposit", w => { w.Map(1).Text("amount"); amount(w); }, wait: Pause);
        await s.State(a, "deposit", w => w.Map(1).Text("amount").Int(5001), wait: Pause);
        Assert.Equal(((5000L, 15_000L), (5000L, 15_000L)), (await Money(s, "a"), await Money(s, "b")));

        // Without a mark, with a strange one, or with an order that does not exist, there is no answer at all.
        await Task.Delay(Pause);
        int before = a.Got.Count;
        a.Emit("scarlett-bank:page:order", new MpWriter().Array(2).Text("send").Map(2).Text("to").Text(to).Text("amount").Int(10));
        s.Order(a, "send", To(to, 10), "x");
        s.Order(a, "send", To(to, 10), new string('m', 500));
        s.Order(a, "state");
        a.Emit("scarlett-bank:page:order", new MpWriter().Array(0));
        a.Emit("scarlett-bank:page:order", new MpWriter().Array(1).Array(0));
        foreach (string e in new[] { "scarlett-phone:moneyMoved", "esx:addAccountMoney", "QBCore:Server:OnMoneyChange", "scarlett-phone:character" }) a.Emit(e, new MpWriter().Array(5).Int(b.Number).Text("bank").Int(5000).Text("forged").Text("forged"));
        a.Emit("scarlett:moneyMoved", new MpWriter().Array(6).Int(b.Number).Int(0).Int(5000).Text("forged").Text("x").Raw(MpWriter.Nil));
        await a.Quiet();
        Assert.DoesNotContain(a.Got.Skip(before), m => m.Kind == ScriptMessageKind.Event && m.Name.StartsWith("scarlett-bank"));
        Assert.DoesNotContain("forged", await s.State(b, "look"));
        Assert.Equal(((5000L, 15_000L), (5000L, 15_000L)), (await Money(s, "a"), await Money(s, "b")));
        OnlyThatMoney(s);
        Assert.Empty(s.Complaints);
    }
}
