using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Somebody that a resource hangs from another player or from a vehicle, and what the game of a player says of its body.</summary>
public sealed class CarriedPlayerTests
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nscarlett_dialect 'fivem'\nserver_script 's.lua'\n";
    private const string Script = """
        RegisterCommand('tcarry', function(_, a) print('carry', ScarlettAttachPlayer(tonumber(a[1]), GetPlayerPed(a[2]), 0, 0.27, 0.15, 0.63, 0.5, 0.5, 180.0)) end)
        RegisterCommand('tboot', function(_, a) print('boot', ScarlettAttachPlayer(tonumber(a[1]), car, 'boot', vector3(0.0, -2.0, 0.5))) end)
        RegisterCommand('tdrop', function(_, a) print('drop', ScarlettDetachPlayer(tonumber(a[1])), ScarlettGetPlayerCarrier(tonumber(a[1]))) end)
        RegisterCommand('twho', function(_, a) print('who', ScarlettGetPlayerCarrier(tonumber(a[1])) == GetPlayerPed(a[2])) end)
        RegisterCommand('tapart', function(_, a) SetPlayerRoutingBucket(tonumber(a[1]), tonumber(a[2])) end)
        RegisterCommand('tdown', function(_, a) SetPedToRagdoll(GetPlayerPed(a[1]), 1000, 2000, 0) end)
        AddEventHandler('scarlett:playerDetached', function(player, by, why) print('let go', player, why) end)
        CreateThread(function()
            car = CreateVehicle(0xE35F4C932B2E9C3F, 103.0, 0.0, 0.0, 0.0)
            while not DoesEntityExist(car) do Wait(0) end
            print('ready')
        end)
        """;

    [Fact]
    public async Task SomebodyIsCarried_UntilTheyAreLetGo_OrCannotBe()
    {
        await using CoreBench s = new("carry", null, ("carry/fxmanifest.lua", Manifest), ("carry/s.lua", Script));
        await s.Say("ready");
        CoreBench.Person ana = await s.EnterAsync("a", "Ana", 101), bea = await s.EnterAsync("b", "Bea", 102), cai = await s.EnterAsync("c", "Cai", 160);
        void Do(string line) => s.Do(line);
        string? Tie(CoreBench.Person who, CoreBench.Person seen) => seen.Client.State(ScriptWorld.PlayerBag + who.Number, ScriptWorld.TiedKey);

        Do($"/tcarry {bea.Number} {ana.Number}");
        await s.Say("carry\ttrue");
        string carried = ScriptClient.Show(new MpWriter().Array(9).Int(0).Int(ana.Number).Text("0").Number(0.27).Number(0.15).Number(0.63).Number(0.5).Number(0.5).Number(180).ToArray());
        Assert.True(await s.Until(() => Tie(bea, cai) == carried && Tie(bea, bea) == carried), "the others are not told who is carried");
        Do($"/twho {bea.Number} {ana.Number}");
        await s.Say("who\ttrue");
        Do($"/tcarry {bea.Number} {ana.Number}");
        await s.Say("carry\tfalse\talready carried");
        Do($"/tcarry {ana.Number} {bea.Number}");
        await s.Say("carry\tfalse\tcarries somebody");
        Do($"/tcarry {cai.Number} {ana.Number}");
        await s.Say("carry\tfalse\tthe other one carries somebody");
        Do($"/tdrop {bea.Number}");
        await s.Say("drop\ttrue\t0");
        await s.Say($"let go\t{bea.Number}\treleased");
        Do($"/tcarry {cai.Number} {ana.Number}");
        await s.Say("carry\tfalse\ttoo far away");
        Do($"/tcarry {ana.Number} {ana.Number}");
        await s.Say("carry\tfalse\tthe same player");

        Do($"/tboot {bea.Number}");
        await s.Say("boot\ttrue");
        Do($"/tapart {bea.Number} 5");
        await s.Say($"let go\t{bea.Number}\tdimension");
        Assert.True(await s.Until(() => Tie(bea, cai) == "c0"), "they are still carried");
        Do($"/tapart {bea.Number} 0");

        // A fall is an order for the game of that player.
        Do($"/tdown {bea.Number}");
        Assert.True(await s.Until(() => bea.Client.Of(ScriptMessageKind.Event).Any(e => e.Name == ScriptWorld.OrderEvent)), "nobody falls");

        // What the game of a player says of its own body.
        byte[] Own(long to, double x) => new MpWriter().Array(9).Int(0).Int(to).Text("#3").Number(x).Number(0).Number(0).Number(0).Number(0).Number(0).ToArray();
        void Says(CoreBench.Person who, string key, byte[] data) => who.Client.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, ScriptWorld.PlayerBag + who.Number, key) { Data = data });
        string? Sees(string key) => cai.Client.State(ScriptWorld.PlayerBag + ana.Number, key);
        Says(ana, ScriptWorld.TiedKey, Own(bea.Number, 0.5));
        Says(ana, ScriptWorld.TiedOwnKey, Own(cai.Number, 0.5));
        Says(ana, ScriptWorld.TiedOwnKey, Own(ana.Number, 0.5));
        Says(ana, ScriptWorld.TiedOwnKey, Own(bea.Number, 20));
        Says(ana, ScriptWorld.WeaponsKey, new MpWriter().Array(1).Text("knife").ToArray());
        Says(ana, ScriptWorld.WeaponsKey, new MpWriter().Array(1).Int(0).ToArray());
        Says(ana, ScriptWorld.WeaponsKey, new MpWriter().Array(1).Int(0xA2719263).ToArray());
        Assert.True(await s.Until(() => Sees(ScriptWorld.WeaponsKey) is not null), "the others do not know which weapons somebody carries");
        Assert.Equal(ScriptClient.Show(new MpWriter().Array(1).Int(0xA2719263).ToArray()), Sees(ScriptWorld.WeaponsKey));
        Assert.Null(Sees(ScriptWorld.TiedOwnKey));
        Assert.Null(Sees(ScriptWorld.TiedKey));
        Says(ana, ScriptWorld.TiedOwnKey, Own(bea.Number, 0.5));
        Assert.True(await s.Until(() => Sees(ScriptWorld.TiedOwnKey) == ScriptClient.Show(Own(bea.Number, 0.5))), "what a resource did in one game is not seen in the others");
    }
}
