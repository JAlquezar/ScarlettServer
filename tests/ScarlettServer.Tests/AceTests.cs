using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A permission says which rule decided it.</summary>
public sealed class AceTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-ace-{Guid.NewGuid():N}")).FullName;

    public void Dispose() => TestFolder.Delete(_dir);

    [Fact]
    public void TheMostExactRuleDecides_AndBetweenTwoAsExact_TheOneThatDenies()
    {
        var ace = new AcePermissionService(Path.Combine(_dir, "ace.json"));
        ace.AddPrincipal("identifier.ana", "group.mod");
        AceDecision d = ace.Explain(["identifier.ana"], "command.kick");
        Assert.True(d.Allowed);
        Assert.Equal(new AceRule("group.mod", "command.kick", true), d.Rule);
        Assert.Equal(["identifier.ana", "group.mod"], d.Through);

        ace.AddAce("builtin.everyone", "command.kick", allow: false);
        d = ace.Explain(["identifier.ana"], "command.kick");
        Assert.Equal((false, "builtin.everyone"), (d.Allowed, d.Rule!.Principal));
        ace.RemoveAce("builtin.everyone", "command.kick");
        ace.AddAce("builtin.everyone", "command", allow: false);  // less exact
        Assert.True(ace.Explain(["identifier.ana"], "command.kick").Allowed);
        d = ace.Explain(["identifier.ana"], "command.ban");
        Assert.Equal((false, "command"), (d.Allowed, d.Rule!.AceObject));
        Assert.Equal((false, null), (ace.Explain(["identifier.ana"], "other").Allowed, ace.Explain(["identifier.ana"], "other").Rule));
    }

    [Fact]
    public async Task FromTheConsole_ForAPlayerAGroupOrAResource()
    {
        await using CoreBench s = new("admin");
        await s.EnterAsync("boss", "Boss", 10, admin: true);
        await s.EnterAsync("ana", "Ana Belen", 50);
        s.Do("/test_ace boss command.ban");
        await s.Say("Boss may command.ban: add_ace group.admin command.* allow");
        s.Do("/test_ace ana command.ban");
        await s.Say("Ana Belen may NOT command.ban: no rule speaks of it. To allow it: add_ace identifier.license:ana command.ban allow");
        s.Server.Host.Ace.AddAce("identifier.license:ana", "command.ban");
        s.Do("/test_ace ana command.ban");
        await s.Say("Ana Belen may command.ban: add_ace identifier.license:ana command.ban allow");
        s.Server.Host.Ace.AddAce("player.2", "command.ban", allow: false);  // the number, as the scripts see it
        s.Do("/test_ace ana command.ban");
        await s.Say("Ana Belen may NOT command.ban: add_ace player.2 command.ban deny");
        s.Do("/test_ace group.owner command.kick");
        await s.Say("group.owner may command.kick: add_ace group.mod command.kick allow  (through group.owner > group.admin > group.mod)");
        s.Do("/test_ace resource.shop kick");
        await s.Say("For the order /kick, ask about command.kick");
        s.Do("/test_ace nobody command.kick");
        await s.Say("Player 'nobody' is not online");
        s.Do("/test_ace");
        await s.Say("Usage: /test_ace");
    }
}
