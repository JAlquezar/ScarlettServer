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
