using System.Text;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>No two people with the same name, no name with a word that the owner does not want, and the lines for one person.</summary>
public sealed class PlayerNamesTests
{
    [Theory]
    [InlineData("Ana", "Ana (2)")]
    [InlineData("ANA", "ANA (2)")]
    [InlineData("\u0410na", "\u0410na (2)")]   // the first letter is from another alphabet
    [InlineData("A.n.a", "A.n.a (2)")]
    [InlineData("\u00c1na", "\u00c1na (2)")]
    [InlineData("Anabel", "Anabel")]
    [InlineData("Bea", "Bea (3)")]             // somebody is already Bea2
    [InlineData("***", "***")]
    public void WhoLooksLikeSomebodyInside_GetsANumber(string name, string here) => Assert.Equal(here, PlayerNames.For(name, [], ["Ana", "Bea", "Bea2"]));

    [Fact]
    public void ALongName_KeepsItsNumber()
    {
        string name = new('x', PlayerNames.MostLetters);
        Assert.Equal(new string('x', 28) + " (2)", PlayerNames.For(name, [], [name]));
    }

    [Theory]
    [InlineData("B4dW0rd", true)]
    [InlineData("the b-a-d word", true)]
    [InlineData("b\u0430dword", true)]
    [InlineData("good", false)]
    public void AWordOfTheList_IsSeenAlsoInDisguise(string name, bool has)
    {
        Assert.Equal(has, PlayerNames.HasWord(name, ["badword"]));
        Assert.Equal(has ? "Player" : name, PlayerNames.For(name, ["badword"], []));
    }

    [Fact]
    public void WhatCannotBeSeen_IsNotPartOfAName() => Assert.Equal("Ana", PlayerNames.Visible("A\u200bn\u202ea\u0007"));

    [Fact]
    public async Task TwoWithTheSameName_AreToldApart_AndTheOwnerDecides()
    {
        await using UdpTestServer srv = new(c => c.BaseResources = "off");
        await srv.EnterAsync("one", "Ana");
        await srv.EnterAsync("two", "ana");
        string Name(string id) => srv.Host.UdpRelay!.FindPlayer(id)!.Name;
        Assert.Equal("Ana, ana (2)", $"{Name("one")}, {Name("two")}");

        Assert.True(ConsoleCommandProcessor.TryExecute("/names off", srv.Host, srv.Config));
        Assert.True(ConsoleCommandProcessor.TryExecute("/names block BadWord", srv.Host, srv.Config));
        Assert.Equal(["badword"], srv.Config.BlockedNameWords);
        await srv.EnterAsync("three", "Ana");
        await srv.EnterAsync("four", "xX_B4dword_Xx");
        Assert.Equal("Ana, Player", $"{Name("three")}, {Name("four")}");
        Assert.True(ConsoleCommandProcessor.TryExecute("/names allow badword", srv.Host, srv.Config));
        Assert.Empty(srv.Config.BlockedNameWords);
    }

    [Fact]
    public async Task ALineForOnePerson_ReachesOnlyThem_AndIsAnswered()
    {
        var log = new List<string>();
        await using UdpTestServer srv = new(c => c.BaseResources = "", prepare: host => host.Log += line => { lock (log) log.Add(line); });
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana"), b = await ScriptClient.EnterAsync(srv, "b", "Bea Gil"), c = await ScriptClient.EnterAsync(srv, "c", "Carla");
        static void Type(ScriptClient who, string line) => who.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: line));
        static bool Heard(ScriptClient who, params string[] parts) =>
            who.Of(ScriptMessageKind.Event).Where(m => m.Name == "chat:private").Select(m => Encoding.UTF8.GetString(m.Data)).Any(l => parts.All(l.Contains));

        Type(a, "w bea are you there");
        await a.Until(() => Heard(a, "private_to", "Bea Gil", "are you there"), "and the one who wrote it sees that it went");
        await b.Until(() => Heard(b, "private_from", "Ana", "are you there"), "the one it is for reads it");
        Type(b, "r yes I am");
        await b.Pump();
        await a.Until(() => Heard(a, "private_from", "Bea Gil", "yes I am"), "the answer goes to the last one");
        Type(c, "r hello");
        await c.Until(() => Heard(c, "private_nobody"), "nobody wrote to this one");
        Type(c, "w Carla hello");
        await c.Until(() => Heard(c, "private_self"), "not to oneself");
        Type(c, "w Ana");
        await c.Until(() => Heard(c, "private_how"), "without a message it says how");
        await c.Quiet();
        Assert.False(Heard(c, "private_from"));
        lock (log) Assert.DoesNotContain(log, l => l.Contains("are you there") || l.Contains("yes I am"));
    }
}
