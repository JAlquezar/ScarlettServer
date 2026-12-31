using Xunit;

namespace ScarlettServer.Tests;

public sealed class BankWithEsxTests() : BankWithAFramework("esx");
public sealed class BankWithQbCoreTests() : BankWithAFramework("qbcore");

/// <summary>The rules of the bank, and what only happens when each player plays a character.</summary>
public abstract class BankWithAFramework(string place) : BankRules(place)
{
    [Fact]
    public async Task WhatOthersPay_IsSeen_AndEachCharacterHasItsOwnPhone()
    {
        await using OfficialScript s = Open(place: _place);
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string first = await Number(s, a);
        s.Do($"/wage {a.Number} 200");
        s.Do($"/write {a.Number} 15150");
        string state = await s.State(a, "look");
        Assert.Contains("bank:15150", state);
        Assert.Contains("a:200", state);
        Assert.Contains("w:Paycheck", state);
        Assert.Contains("a:-50", state);
        Assert.Contains("w:Fine", state);
        state = await s.State(a, "deposit", w => w.Map(1).Text("amount").Int(1000), wait: Pause);
        Assert.Contains("cash:4000", state);
        Assert.Contains("bank:16150", state);
        Assert.Single(state.Split("k:in")[1..]);  // it is one movement, and not one that leaves and another one that arrives
        Assert.Single(state.Split("a:1000")[1..]);
        Assert.DoesNotContain("a:-1000", state);

        // Another character of the same person: another number and other movements. The first one is as it was when they come back to it.
        s.Do($"/character {a.Number} 2");
        state = await s.State(a, "look");
        Assert.Contains("bank:15000", state);
        Assert.DoesNotContain("Paycheck", state);
        Assert.NotEqual(first, await Number(s, a));
        await s.State(b, "send", To(first, 10));
        await s.Hear(b, "gone");
        s.Do($"/character {a.Number} 1");
        Assert.Equal(first, await Number(s, a));
        Assert.Contains("Paycheck", await s.State(a, "look"));

        // While they choose, nobody is behind that phone.
        s.Do($"/character {a.Number} 0");
        int before = a.Got.Count;
        s.Order(a, "look");
        await s.Hear(a, "not_ready", before);
        s.Order(a, "send", To(await Number(s, b), 10));
        await s.State(b, "send", To(first, 10), wait: Pause);
        Assert.Equal((5000L, 15_000L), await Money(s, "b"));
        OnlyThatMoney(s);
        Assert.Empty(s.Complaints);
    }

    /// <summary>The framework takes it from one and then cannot give it to the other.</summary>
    [Fact]
    public async Task IfItCannotArrive_ItGoesBack()
    {
        await using OfficialScript s = Open(place: _place);
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string to = await Number(s, b);
        s.Do($"/broken {b.Number}");
        await s.State(a, "send", To(to, 400));
        await s.Hear(a, "failed");
        s.Do("/broken 0");
        Assert.Equal(((5000L, 15_000L), (5000L, 15_000L)), (await Money(s, "a"), await Money(s, "b")));
        Assert.Contains(s.Log, l => l.Contains("could not be given"));
        Assert.Contains("bank:14900", await s.State(a, "send", To(to, 100), wait: Pause));
    }

    [Fact]
    public async Task TheOwner_KeepsTheMoneyOfScarlett_WithOneOrder()
    {
        await using OfficialScript s = Open(place: _place);
        ScriptClient a = await s.EnterAsync("a", "Ana");
        s.Do($"/wage {a.Number} 7");
        Assert.Contains("bank:15007", await s.State(a, "look"));
        s.Do("/set scarlett_phone_money scarlett");
        Assert.Contains("bank:15000", await s.State(a, "look"));
        s.Do("/set scarlett_phone_money auto");
        Assert.Contains("bank:15007", await s.State(a, "look"));
        Assert.Empty(s.Complaints);
    }
}
