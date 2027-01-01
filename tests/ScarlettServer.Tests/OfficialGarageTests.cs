using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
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
        await s.Ask(a, "garage list", "empty");
        Assert.Equal("money|5000|15000", await s.Ask(a, "garage prices", "money"));
        Assert.Equal("bought|Emperor Sultan|1", await s.Ask(a, "garage buy SULTAN", "bought"));
        Assert.Equal(8000, Money(s, "a"));
        Assert.Equal("poor|12000", await s.Ask(a, "garage buy sultan", "poor"));
        Assert.Equal(8000, Money(s, "a"));
        Assert.StartsWith("car|1|Emperor Sultan|", await s.Ask(a, "garage list", "car"));
        await s.Ask(a, "garage buy ../../x", "unknown");
        await s.Ask(a, "garage out x", "which");
        await s.Ask(a, "garage out 1.5", "which");
        await s.Ask(a, "garage nothing", "help");

        Assert.Equal("sold|Emperor Sultan|6000", await s.Ask(a, "garage sell 1", "sold"));
        Assert.Equal(14000, Money(s, "a"));
        await s.Ask(a, "garage list", "empty");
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
        Assert.True(s.Server.Relay.AmendVehicle(car, x => x with { Fuel = 60 }));  // it was driven for a while
        await s.Ask(a, "garage store", "stored");
        Assert.Empty(Cars(s));
        await s.Ask(a, "garage out 1", "is_out");
        Assert.InRange(s.Server.Relay.VehicleStateOf(Assert.Single(Cars(s)))!.Fuel, 56, 60);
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

    /// <summary>The car of somebody is on their map from the moment that it is out, and only on theirs.</summary>
    [Fact]
    public async Task TheCar_IsOnTheMapOfItsOwner_UntilItIsStored()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        await s.Ask(a, "garage buy bmx", "bought");
        int before = a.Got.Count;
        await s.Ask(a, "garage out 1", "is_out");
        Assert.StartsWith("[Tuff BMX,", await s.Event(a, "where", before));
        before = a.Got.Count;
        await a.Quiet(2500);
        Assert.DoesNotContain(a.Got.Skip(before), m => m.Name == "scarlett-garage:where");  // it did not move: nothing to say
        await s.Ask(a, "garage find", "found");
        await s.Event(a, "way", before);

        // Its owner gets in, and out again.
        uint car = Assert.Single(Cars(s)), sequence = 5000;
        before = a.Got.Count;
        a.Extra = () => [(UdpTestServer.Movement("a", ++sequence, 300, 0, car: car), false)];
        Assert.Equal("[]", await s.Event(a, "where", before));
        before = a.Got.Count;
        a.Extra = () => [(UdpTestServer.Movement("a", ++sequence, 300, 0), false)];
        Assert.StartsWith("[Tuff BMX,", await s.Event(a, "where", before));
        before = a.Got.Count;
        a.Extra = null;
        Assert.True(s.Server.Relay.DeleteScriptEntity(car));
        Assert.Equal("[]", await s.Event(a, "where", before));
        Assert.DoesNotContain(b.Got, m => m.Name == "scarlett-garage:where");

        await s.Ask(a, "garage out 1", "is_out");
        before = a.Got.Count;
        await s.Ask(a, "garage sell 1", "sell_in");
        Assert.DoesNotContain(a.Got.Skip(before), m => m.Name == "scarlett-garage:where");
        Assert.Empty(s.Complaints);
    }

    /// <summary>What was put on a car in a workshop used to be lost: it came out of the garage as it was bought.</summary>
    [Fact]
    public async Task WhatWasPutOnTheCar_IsKept_HoweverItGoesBackToTheGarage()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        ScarlettServer.Services.Net.EntityRegistry all = s.Server.Relay.Entities;
        byte[] first = [7, 0, 0, 0, 1, 1, 1, 1], painted = [7, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2], again = [7, 0, 0, 0, 3, 3, 3, 3];
        await s.Ask(a, "garage buy bmx", "bought");
        await s.Ask(a, "garage buy bmx", "bought");
        await s.Ask(a, "garage out 1", "is_out");
        Assert.Empty(all.LookOf(Assert.Single(Cars(s))));  // as the game makes it
        Assert.True(all.SetLook(Cars(s)[0], first));
        Assert.True(all.SetLook(Cars(s)[0], painted));
        await s.Ask(a, "garage store", "stored");
        await s.Ask(a, "garage out 2", "is_out");
        Assert.Empty(all.LookOf(Assert.Single(Cars(s))));  // each one has its own
        await s.Ask(a, "garage store", "stored");
        await s.Ask(a, "garage out 1", "is_out");
        Assert.Equal(painted, all.LookOf(Assert.Single(Cars(s))));

        // The player leaves without keeping it, and comes back.
        Assert.True(all.SetLook(Cars(s)[0], again));
        s.Server.Host.KickPlayer("a", "bye");
        await b.Until(() => Cars(s).Length == 0, "the car of who left stays");
        a = await s.EnterAsync("a", "Ana");
        await s.Ask(a, "garage out 1", "is_out");
        Assert.Equal(again, all.LookOf(Assert.Single(Cars(s))));

        // It is wrecked: the garage brings it back as it was. What is sold is not what the next one has.
        Assert.True(all.SetLook(Cars(s)[0], painted));
        Assert.True(s.Server.Relay.DeleteScriptEntity(Cars(s)[0]));
        await s.Ask(a, "garage out 1", "is_out");
        Assert.Equal(again, all.LookOf(Assert.Single(Cars(s))));
        await s.Ask(a, "garage store", "stored");
        await s.Ask(a, "garage sell 1", "sold");
        await s.Ask(a, "garage out 1", "is_out");
        Assert.Empty(all.LookOf(Assert.Single(Cars(s))));
        Assert.Empty(s.Complaints);
    }

    /// <summary>What app.js asks for, through the script of the player.</summary>
    private static async Task<string> FromPage(OfficialScript s, ScriptClient c, Action<MpWriter> args, string answer = "state")
    {
        await Task.Delay(260);
        int before = c.Got.Count;
        var w = new MpWriter();
        args(w);
        c.Emit("scarlett-garage:order", w);
        return await s.Event(c, answer, before);
    }

    [Fact]
    public async Task ThePage_KnowsWhatThereIs_AndItsOrdersFollowTheSameRules()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "garage shop"));
        string open = await s.Event(a, "open");
        Assert.StartsWith("[shop,{", open);
        Assert.Contains("cash:5000", open);
        Assert.Contains("bank:15000", open);
        Assert.Contains("most:10", open);
        Assert.Contains("cars:[]", open);

        string state = await FromPage(s, a, w => w.Array(2).Text("buy").Text("sultan"));
        Assert.Contains("name:Emperor Sultan", state);
        Assert.Contains("back:6000", state);
        Assert.Equal(8000, Money(s, "a"));
        state = await FromPage(s, a, w => w.Array(2).Text("out").Text("1"));
        Assert.Contains("out:true", state);
        Assert.Contains("locked:false", state);
        Assert.Contains("locked:true", await FromPage(s, a, w => w.Array(2).Text("lock").Text("")));

        // Two clicks at once buy one car, and with no money for it, none.
        int before = a.Got.Count;
        await Task.Delay(260);
        for (int i = 0; i < 2; i++) a.Emit("scarlett-garage:order", new MpWriter().Array(2).Text("buy").Text("bmx"));
        await s.Hear(a, "later", before);
        Assert.Equal(7600, Money(s, "a"));
        await FromPage(s, a, w => w.Array(2).Text("buy").Text("infernus2"));
        Assert.Equal(7600, Money(s, "a"));

        // Whoever writes their own events gets nothing out of it.
        await Task.Delay(260);
        before = a.Got.Count;
        a.Emit("scarlett-garage:order", new MpWriter().Array(2).Text("look2").Text("1"));
        a.Emit("scarlett-garage:order", new MpWriter().Array(1).Array(0));
        a.Emit("scarlett-garage:order", new MpWriter().Array(0));
        a.Emit("scarlett-garage:order", new MpWriter().Array(2).Text("cars").Text("1"));
        await a.Quiet(300);
        Assert.DoesNotContain(a.Got.Skip(before), m => m.Kind == ScriptMessageKind.Event && m.Name.StartsWith("scarlett-garage"));
        await FromPage(s, a, w => w.Array(2).Text("sell").Array(1).Int(1));
        await FromPage(s, a, w => w.Array(2).Text("buy").Text(new string('x', 5000)));
        Assert.Equal(7600, Money(s, "a"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheConfigOfVersion100_KeepsWorking_AndThePageCanBeTurnedOff()
    {
        // The owner keeps their own config.lua when the resource is updated: it knows nothing of what came later.
        const string old = "Config = { language = 'auto', most = 1, resale = 0.5, reach = 15.0, shop = { { model = 'bmx', name = 'Tuff BMX', price = 400 } } }";
        await using (OfficialScript s = new("scarlett-garage", prepare: host => File.WriteAllText(Path.Combine(host.Resources.DirectoryPath, "scarlett-garage", "config.lua"), old)))
        {
            ScriptClient a = await s.EnterAsync("a", "Ana");
            a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "garage"));
            Assert.StartsWith("[cars,{", await s.Event(a, "open"));
            await s.Ask(a, "garage buy bmx", "bought");
            await s.Ask(a, "garage buy bmx", "full");
            Assert.Empty(s.Complaints);
        }
        await using (OfficialScript s = new("scarlett-garage", prepare: host => File.AppendAllText(Path.Combine(host.Resources.DirectoryPath, "scarlett-garage", "config.lua"), "\nConfig.page = false\n")))
        {
            ScriptClient a = await s.EnterAsync("a", "Ana");
            await s.Ask(a, "garage", "empty");
            await s.Ask(a, "garage shop", "money");
            Assert.Empty(s.Complaints);
        }
    }
}
