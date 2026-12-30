using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-groups.</summary>
public sealed class OfficialGroupsTests
{
    private static OfficialScript Open(string pvp = "on", string invitation = "60") => new("scarlett-groups", c => c.Pvp = pvp, host =>
    {
        string config = Path.Combine(host.Resources.DirectoryPath, "scarlett-groups", "config.lua");
        File.WriteAllText(config, File.ReadAllText(config).Replace("invitation = 60", "invitation = " + invitation));
        // Another resource may silence somebody, and ask who is with whom.
        string other = Path.Combine(host.Resources.DirectoryPath, "other");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
        File.WriteAllText(Path.Combine(other, "s.lua"), """
            RegisterCommand('hush', function(_, a) SetPlayerChatMuted(tonumber(a[1]), true) end)
            RegisterCommand('together', function(_, a) print('together', exports['scarlett-groups']:AreTogether(a[1], a[2])) end)
            RegisterCommand('rule', function() print('rule', GetConvar('scarlett_pvp', '?')) end)
            """);
    });

    private static IEnumerable<string> Heard(ScriptClient c, string what) => c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-groups:" + what).Select(m => OfficialScript.Words(m.Data));
    private static bool Hurts(OfficialScript s, string one, string other) => s.Server.Host.Pvp.MayHurt(one, other);

    private static async Task Join(OfficialScript s, ScriptClient leader, ScriptClient other, string name)
    {
        await s.Ask(leader, "group invite " + name, "invited");
        await s.Hear(other, "invitation");
        Assert.Equal("joined|" + name, await s.Ask(other, "group accept", "joined"));
    }

    private static Action<MpWriter> Who(ScriptClient c) => w => w.Map(1).Text("player").Int(c.Number);

    /// <summary>All that the orders do, with the buttons of the page.</summary>
    [Fact]
    public async Task ThePage_DoesTheSame_WithTheSameRules()
    {
        await using OfficialScript s = Open();
        s.Do("/base on");
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea Luz", 5), c = await s.EnterAsync("c", "Carl", 900);
        string state = await s.State(a, "look");
        Assert.Contains("members:[]", state);
        Assert.Contains("name:Bea Luz", state);
        Assert.Contains("name:Carl", state);
        Assert.Contains("waiting:true", await s.State(a, "invite", Who(b)));
        Assert.Contains("invitation:Ana", await s.State(b, "look"));
        await s.State(b, "decline");
        Assert.Equal("declined|Bea Luz", await s.Hear(a, "declined"));
        Assert.DoesNotContain("invitation:", await s.State(b, "look"));
        await s.State(a, "invite", Who(b), wait: 320);
        state = await s.State(b, "accept", wait: 320);
        Assert.Contains($"leader:{a.Number}", state);
        Assert.Contains("safe:true", state);
        Assert.Contains("x:5", state);
        Assert.False(Hurts(s, "a", "b"));

        // Only who leads. The number of another one, or something that is not one, does nothing.
        await s.State(b, "invite", Who(c), wait: 320);
        await s.Hear(b, "only_leader");
        await s.State(b, "kick", Who(a), wait: 320);
        foreach (Action<MpWriter> about in new Action<MpWriter>[] { Who(c), w => w.Map(0), w => w.Map(1).Text("player").Text("Bea Luz"), w => w.Map(1).Text("player").Number(1.5), w => w.Array(0), w => w.Map(1).Text("player").Int(-1) })
            await s.State(a, "kick", about, wait: 320);
        Assert.Contains($"leader:{a.Number}", await s.State(b, "look"));

        state = await s.State(a, "say", w => w.Map(1).Text("text").Text(" <i>hello</i> \n you "), wait: 320);
        Assert.Contains("x:<i>hello</i>   you", state);
        await b.Until(() => Heard(b, "say").Any(), "the group does not hear what the page says");
        await s.State(a, "say", w => w.Map(1).Text("text").Text(new string('x', 5000)), wait: 750);
        Assert.Contains("x:" + new string('x', 200) + "}", (await s.State(b, "look")).Replace(",", "}"));
        s.Do($"/hush {b.Number}");
        await s.State(b, "say", w => w.Map(1).Text("text").Text("from the silence"), wait: 320);
        await s.Hear(b, "muted");

        await s.State(a, "leader", Who(b), wait: 320);
        Assert.Contains("members:[]", await s.State(a, "leave", wait: 320));
        Assert.Contains("members:[]", await s.State(b, "look"));
        Assert.True(Hurts(s, "a", "b"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task AGroup_NeedsAnInvitation_AndOnlyItHearsItsOwn()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea Luz", 5), c = await s.EnterAsync("c", "Carl", 10);
        await s.Ask(a, "group", "alone");
        await s.Ask(b, "group accept", "no_invitation");
        await s.Ask(a, "group invite nobody", "who");
        await s.Ask(a, "group invite " + a.Number, "yourself");
        Assert.True(Hurts(s, "a", "b"));
        await Join(s, a, b, "Bea Luz");
        Assert.Equal("members|2|6|Ana *, Bea Luz", await s.Ask(b, "group", "members"));
        Assert.Equal((false, false, true, true), (Hurts(s, "a", "b"), Hurts(s, "b", "a"), Hurts(s, "a", "c"), Hurts(s, "c", "b")));
        await s.Ask(b, "group invite carl", "only_leader");
        s.Do($"/together {a.Number} {b.Number}");
        await a.Until(() => s.Log.Any(l => l.Contains("together\ttrue")), "another resource cannot ask");

        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "g hello there"));
        await a.Until(() => Heard(a, "say").Any(), "who talks does not see it");
        await b.Until(() => Heard(b, "say").Contains("Ana|hello there"), "the group does not hear");
        await b.Until(() => Heard(b, "places").Any(), "the group does not know where they are");
        await c.Quiet(1200);
        Assert.Empty(Heard(c, "say"));
        Assert.Empty(Heard(c, "places"));
        s.Do("/hush " + a.Number);
        await s.Ask(a, "g again", "muted");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoLeads_IsReplaced_AndOneAloneIsNotAGroup()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5), c = await s.EnterAsync("c", "Carl", 10);
        await Join(s, a, b, "Bea");
        await Join(s, a, c, "Carl");
        await s.Ask(a, "group invite Bea", "has_group");
        s.Server.Host.KickPlayer("a", "bye");
        Assert.Equal("leads|Bea", await s.Hear(b, "leads"));
        await s.Ask(b, "group kick Carl", "over");
        await s.Hear(c, "kicked_you");
        Assert.True(Hurts(s, "b", "c"));
        await s.Ask(b, "group", "alone");
        await Join(s, c, b, "Bea");  // and they may begin again
        Assert.False(Hurts(s, "b", "c"));
        s.Do("/resource stop scarlett-groups");
        await b.Until(() => s.Server.Host.Pvp.Rule == PvpRule.On && Hurts(s, "b", "c"), "the rule did not come back");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task AnOldInvitation_IsWorthNothing()
    {
        await using OfficialScript s = Open(invitation: "1");
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        await s.Ask(a, "group invite b", "invited");
        await b.Quiet(1200);
        await s.Ask(b, "group accept", "no_invitation");
        await s.Ask(a, "group invite b", "invited");
        s.Server.Host.KickPlayer("a", "bye");
        await b.Quiet(200);
        await s.Ask(b, "group accept", "no_invitation");
        Assert.Empty(s.Complaints);
    }

    [Theory]
    [InlineData("off", PvpRule.Off)]
    [InlineData("opt-in", PvpRule.OptIn)]
    public async Task WhatTheOwnerClosed_StaysClosed(string pvp, PvpRule rule)
    {
        await using OfficialScript s = Open(pvp);
        ScriptClient a = await s.EnterAsync("a", "Ana");
        s.Do("/rule");
        await a.Until(() => s.Log.Any(l => l.Contains("rule\t" + pvp)), "a script does not see the rule of the server");
        Assert.Equal(rule, s.Server.Host.Pvp.Rule);
        s.Do("/resource stop scarlett-groups");
        await a.Quiet(200);
        Assert.Equal(rule, s.Server.Host.Pvp.Rule);
    }
}
