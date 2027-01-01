using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The benches of the map: whose each one is.</summary>
public sealed class CitySeatsTests
{
    private static MpWriter Asks(long number, double x, double y, double z) => new MpWriter().Array(3).Int(number).Bool(true).Vector(x, y, z);

    private static string Seat(CoreBench.Person who, int number) =>
        who.Client.Of(ScriptMessageKind.BagSet).LastOrDefault(m => m.Name == $"player:{number}" && m.Key == ScriptWorld.SeatKey) is { } m ? CoreBench.Read(m.Data)?.ToJsonString() ?? "" : "";

    [Fact]
    public async Task OnlyOneSitsInEachSeat_AndItIsFreeAgainWhenTheyGo()
    {
        await using CoreBench s = new("scarlett", null, ("server.cfg", "setr scarlett_language en\n"));
        CoreBench.Person ana = await s.EnterAsync("ana", "Ana", 0), ben = await s.EnterAsync("ben", "Ben", 1);
        double where = 1;
        uint sequence = 1000;
        ben.Client.Extra = () => [(UdpTestServer.Movement("ben", ++sequence, where), false)];
        string Of(int number) => Seat(ben, number);
        async Task Says(int number, string text, string why) => Assert.True(await s.Until(() => Of(number).Contains(text, StringComparison.Ordinal)), $"{why}: {Of(number)}");
        async Task Free(int number, string why) => Assert.True(await s.Until(() => Of(number) == ""), $"{why}: {Of(number)}");

        ana.Client.Emit(ScriptWorld.SeatAskedEvent, Asks(1, 3, 0, 0));
        await Says(1, "true", "the seat was free");
        ben.Client.Emit(ScriptWorld.SeatAskedEvent, Asks(1, 3.1, 0.1, 0));
        await Says(2, "taken", "two in the same seat");
        await Task.Delay(300);
        ben.Client.Emit(ScriptWorld.SeatAskedEvent, Asks(2, 3.8, 0, 0));
        await Says(2, "true", "the one at its side is another");
        await Task.Delay(300);
        ben.Client.Emit(ScriptWorld.SeatAskedEvent, Asks(3, 60, 0, 0));
        await Says(2, "far", "one that is far away");

        ana.Client.Emit(ScriptWorld.SeatAskedEvent, new MpWriter().Array(2).Int(1).Bool(false));
        await Free(1, "she got up");
        await Task.Delay(300);
        ben.Client.Emit(ScriptWorld.SeatAskedEvent, Asks(4, 3, 0, 0));
        await Says(2, "true", "now it is free");
        where = 80;
        await Free(2, "he went away without saying it");

        ana.Client.Emit(ScriptWorld.SeatAskedEvent, Asks(5, 3, 0, 0));
        await Says(1, "true", "the seat of who went away");
        s.Do("/set scarlett_seats off");
        await Free(1, "switched off, everybody gets up");
        await Task.Delay(300);
        ana.Client.Emit(ScriptWorld.SeatAskedEvent, Asks(6, 3, 0, 0));
        await Says(1, "off", "switched off, nobody sits");
        Assert.Empty(s.Complaints);
    }
}
