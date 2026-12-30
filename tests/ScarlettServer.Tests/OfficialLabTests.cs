using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-lab.</summary>
public sealed class OfficialLabTests
{
    private static string? Shown(ScriptClient c) => c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-lab:show").Select(m => OfficialScript.Words(m.Data)).LastOrDefault();
    private static string[] Reports(OfficialScript s) => Directory.Exists(Path.Combine(s.Folder, "reports")) ? Directory.GetFiles(Path.Combine(s.Folder, "reports"), "*.md") : [];

    private static async Task Say(ScriptClient c, string order, string shows)
    {
        c.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: order));
        await c.Until(() => Shown(c)?.EndsWith('|' + shows) == true, $"'{order}' does not show '{shows}' but '{Shown(c)}'");
    }

    /// <summary>Ana and Bea may, and the report is in English in any computer.</summary>
    private static OfficialScript Open() => new("scarlett-lab", prepare: host => File.WriteAllText(Path.Combine(host.BaseDirectory, "server.cfg"),
        "setr scarlett_language en\nadd_ace identifier.a command.lab allow\nadd_ace identifier.b command.lab allow\n"));

    [Fact]
    public async Task WithoutPermission_NothingBegins()
    {
        await using var s = new OfficialScript("scarlett-lab");
        ScriptClient a = await s.EnterAsync("a", "Ana");
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "lab start"));
        await a.Quiet(400);
        Assert.Null(Shown(a));
    }

    [Fact]
    public async Task TheReport_HasTheAnswers_WhatWasSeen_AndWhatTheGameNoticed()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await s.Ask(a, "lab yes", "not_started");
        await s.Ask(a, "lab start nothing", "no_test");
        await Say(a, "lab start", "draw");
        await s.Ask(a, "lab start", "already");
        await Say(a, "lab yes", "map");
        await Say(a, "lab no the mark | is not there", "page");
        await Say(a, "lab saltar", "key");
        a.Emit("scarlett-lab:note", new MpWriter().Array(2).Text("key").Text("key_came"));
        a.Emit("scarlett-lab:note", new MpWriter().Array(2).Text("car").Text("key_came"));  // it is not the one that is on
        a.Emit("scarlett-lab:note", new MpWriter().Array(2).Text("key").Text("title"));     // nor is this a note
        await Say(a, "lab sí", "car");
        Assert.Single(s.Server.Relay.Entities.GetAll());
        await Say(a, "lab yes", "thing");
        Assert.Empty(s.Server.Relay.Entities.GetAll());
        await Say(a, "lab back", "car");
        await Say(a, "lab yes", "thing");
        string saved = await s.Ask(a, "lab stop", "saved");
        Assert.StartsWith("saved|3|1|1|reports/", saved);
        string text = File.ReadAllText(Assert.Single(Reports(s)));
        foreach (string line in new[] { "| draw | Yes |  |  |", "| map | No | the mark   is not there |  |", "| page | Skipped |  |  |", "| key | Yes |  | the key arrived |", "| person | Not reached |", "| garage | Not possible | it needs scarlett-garage |", "version " + ServerApiHost.CurrentServerVersion })
            Assert.Contains(line, text);
        Assert.Empty(s.Complaints);
    }

    /// <summary>What the game says about its phone is long, and it is why the test exists.</summary>
    [Fact]
    public async Task ThePhone_TellsWhatItKnows_InThreeSteps()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        string state = "on 542x1174, texture found, " + new string('x', 300) + " end";
        await Say(a, "lab start phone", "phone");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("phone").Text("phone_info").Text("state 9"));
        await Say(a, "lab yes", "screen");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("screen").Text("phone_failed").Text("the game does not give a texture"));
        await Say(a, "lab no", "picture");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("picture").Text("phone_info").Text(state));
        await s.Ask(a, "lab yes", "saved");  // the ones that follow need other resources
        string text = File.ReadAllText(Assert.Single(Reports(s)));
        foreach (string line in new[] { "| phone | Yes |  | phone: state 9 |", "| screen | No |  | the phone failed: the game does not give a texture |", $"| picture | Yes |  | phone: {state} |" })
            Assert.Contains(line, text);
        Assert.Empty(s.Complaints);
    }

    /// <summary>The icons in the phone of the game. The answers go back to the player too, so that one log has it all.</summary>
    [Fact]
    public async Task TheIconsOfThePhone_AreInTheReportAndInTheLogOfThePlayer()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await Say(a, "lab start apps", "apps");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("apps").Text("apps_info").Text("15 icons"));
        a.Emit("scarlett-lab:note", new MpWriter().Array(2).Text("apps").Text("apps_touched"));
        await Say(a, "lab yes", "icons");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("icons").Text("apps_gone").Text("Phone (0x0000000B)"));
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("icons").Text("apps_locked").Text("Map (0x0000000C)"));
        await Say(a, "lab no it opens", "phone");
        await a.Until(() => a.Of(ScriptMessageKind.Event).Count(m => m.Name == "scarlett-lab:answered") == 2, "the answers do not go back to the player");
        await s.Ask(a, "lab stop", "saved");
        string text = File.ReadAllText(Assert.Single(Reports(s)));
        foreach (string line in new[] { "| apps | Yes |  | icons: 15 icons; the icon was touched |", "| icons | No | it opens | this icon goes away: Phone (0x0000000B); this icon is locked: Map (0x0000000C) |" })
            Assert.Contains(line, text);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task LeavingHalfWay_KeepsWhatWasDone()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        await Say(a, "lab start", "draw");
        await Say(a, "lab yes", "map");
        s.Server.Host.KickPlayer("a", "bye");
        await b.Until(() => Reports(s).Length == 1, "the report is lost");
        Assert.Contains("| draw | Yes |", File.ReadAllText(Reports(s)[0]));
        await Say(b, "lab start person", "person");
        await s.Ask(b, "lab stop", "nothing");
        Assert.Single(Reports(s));
        await Say(b, "lab start", "draw");
        await Say(b, "lab no", "map");
        s.Do("/resource stop scarlett-lab");
        await b.Until(() => Reports(s).Length == 2, "stopping loses the report");
        Assert.Empty(s.Complaints);
    }
}
