using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-garage.</summary>
public sealed class OfficialGarageTests
{
    private static OfficialScript Open() => new("scarlett-garage");
    private static long Money(OfficialScript s, string id) => s.Server.Host.Players.GetById(id)!.Stats is var m ? m.Money + m.Bank : 0;
    private static uint[] Cars(OfficialScript s) => [.. s.Server.Relay.Entities.GetAll().Select(e => e.NetId)];

    [Fact]
    public async Task Buying_ChargesOnce_AndTheCarIsKept()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await s.Ask(a, "garage", "empty");
        Assert.Equal("money|5000|15000", await s.Ask(a, "garage shop", "money"));
        Assert.Equal("bought|Emperor Sultan|1", await s.Ask(a, "garage buy SULTAN", "bought"));
        Assert.Equal(8000, Money(s, "a"));
        Assert.Equal("poor|12000", await s.Ask(a, "garage buy sultan", "poor"));
        Assert.Equal(8000, Money(s, "a"));
        Assert.StartsWith("car|1|Emperor Sultan|", await s.Ask(a, "garage", "car"));
        await s.Ask(a, "garage buy ../../x", "unknown");
        await s.Ask(a, "garage out x", "which");
        await s.Ask(a, "garage out 1.5", "which");
        await s.Ask(a, "garage nothing", "help");

        Assert.Equal("sold|Emperor Sultan|6000", await s.Ask(a, "garage sell 1", "sold"));
        Assert.Equal(14000, Money(s, "a"));
        await s.Ask(a, "garage", "empty");
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheCar_GoesOut_IsLocked_AndComesBack()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        await s.Ask(a, "garage buy bmx", "bought");
        await s.Ask(a, "garage out 1", "is_out");
        uint car = Assert.Single(Cars(s));
        await s.Ask(a, "garage out 1", "already");
        await s.Ask(a, "garage sell 1", "sell_in");
        await s.Ask(b, "garage store", "none_out");  // the one of another
        await s.Ask(a, "garage lock", "locked");
        await b.Until(() => b.State("entity:" + car, "garage") is { } g && g.Contains(ScriptClient.Show("locked"u8.ToArray()) + "c3"), "the others do not know that it is closed");
        await s.Ask(a, "garage lock", "unlocked");
        await s.Ask(a, "garage find", "found");
        await s.Ask(a, "garage store", "stored");
        Assert.Empty(Cars(s));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoeverLeaves_AndStopping_LeaveNoCars_AndTheGarageStays()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        await s.Ask(a, "garage buy bmx", "bought");
        await s.Ask(a, "garage out 1", "is_out");
        await s.Ask(b, "garage buy bmx", "bought");
        await s.Ask(b, "garage out 1", "is_out");
        Assert.Equal(2, Cars(s).Length);
        s.Server.Host.KickPlayer("a", "bye");
        await b.Until(() => Cars(s).Length == 1, "the car of who left stays");
        s.Do("/resource stop scarlett-garage");
        await b.Until(() => Cars(s).Length == 0, "the cars stay without their resource");
        s.Do("/resource start scarlett-garage");
        await b.Quiet(300);
        await s.Ask(b, "garage out 1", "is_out");
        Assert.Empty(s.Complaints);
    }
}
