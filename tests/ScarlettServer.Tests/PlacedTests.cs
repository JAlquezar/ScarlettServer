using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>Objects, people and fires that a resource puts in the world, and what somebody or a vehicle carries.</summary>
public sealed class PlacedTests
{
    private const string Script = """
        local M = 0xE35F4C932B2E9C3F
        box = ScarlettPlaceObject(M, 100.0, -20.0, 5.0, 90.0)
        sign = ScarlettPlaceObject(M, vector3(130.0, -20.0, 5.0), nil, { bucket = 4, pitch = 10.0, solid = false, sight = 9000 })
        cook = ScarlettPlacePed(M, 101.0, -20.0, 5.0, 400.0, { scenario = 'WORLD_COOK' })
        guard = ScarlettPlacePed(M, 102.0, -20.0, 5.0, 0.0, { clip = { 'guards', 'idle' } })
        print('bad', ScarlettPlaceObject(M, 0/0, 0.0, 0.0), ScarlettPlaceObject(M, 1e9, 0.0, 0.0), (pcall(ScarlettPlaceObject, 77, 0.0, 0.0, 0.0)))
        RegisterCommand('wear', function(player)
            local one = ScarlettAttachObject(GetPlayerPed(GetPlayers()[1]), M, 57005, 0.1, 0.0, 0.0, 0.0, 90.0, 0.0)
            print('wear', one > 0, ScarlettAttachObject(GetPlayerPed(99), M, 0), ScarlettAttachObject(GetPlayerPed(GetPlayers()[1]), M, 0, 9.0, 0.0, 0.0))
            worn = one
        end)
        RegisterCommand('boot', function()
            car = CreateVehicle(M, 103.0, 0.0, 5.0, 0.0)
            print('car', car, ScarlettAttachObject(car, M, 'boot', vector3(0.0, -1.0, 0.5)) > 0)
        end)
        RegisterCommand('noboot', function() DeleteEntity(car) end)
        RegisterCommand('full', function() local n = 0 for i = 1, 12 do if ScarlettAttachObject(GetPlayerPed(GetPlayers()[1]), M, 0) > 0 then n = n + 1 end end print('fit', n) end)
        RegisterCommand('move', function() print('moved', ScarlettMovePlaced(box, 300.0, 0.0, 6.0, 45.0), ScarlettGetPlaced(box)) end)
        RegisterCommand('less', function() print('less', ScarlettRemovePlaced(cook), ScarlettRemovePlaced(cook), ScarlettRemovePlaced(worn), ScarlettGetPlaced(cook)) end)
        RegisterCommand('fire', function() print('fire', ScarlettStartFire(100.0, 0.0, 5.0, 40, { gas = true, seconds = 60 }) > 0, ScarlettStartFire(1.0, 2.0, 3.0) > 0) end)
        """;

    [Fact]
    public async Task WhatAResourcePlaces_IsForEverybody_AndForWhoComesLater()
    {
        var log = new List<string>();
        bool Said(string text) { lock (log) return log.Any(l => l.Contains(text)); }
        string All() { lock (log) return string.Join("\n", log); }
        await using var srv = new UdpTestServer(c => { }, host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            foreach ((string name, string script) in new[] { ("a", Script), ("b", "RegisterCommand('thief', function() for i = 1, 40 do ScarlettRemovePlaced(i) end print('tried') end)") })
            {
                string dir = Path.Combine(host.Resources.DirectoryPath, name);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nscarlett_dialect 'fivem'\nserver_script 's.lua'");
                File.WriteAllText(Path.Combine(dir, "s.lua"), script);
            }
        });
        void Do(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        uint sequence = 0;
        c.Extra = () => [(Movement("p", ++sequence, 100), false)];
        string? Global(string key) => c.State(ScriptWorld.GlobalBag, key);
        string? Of(string place) => Global(ScriptWorld.PlacedKey + ":" + place);
        string mine = ScriptWorld.PlayerBag + c.Number;
        const long M = unchecked((long)0xE35F4C932B2E9C3F);
        static MpWriter One(MpWriter w, int id, bool person, double x, double y, double z, double heading, double sight, string does = "", string clip = "", double pitch = 0, bool solid = true) =>
            w.Array(13).Int(id).Bool(person).Int(M).Number(x).Number(y).Number(z).Number(pitch).Number(0).Number(heading).Bool(solid).Number(sight).Text(does).Text(clip);

        string street = ScriptClient.Show(One(One(One(new MpWriter().Array(3), 1, false, 100, -20, 5, 90, 120), 3, true, 101, -20, 5, 40, 80, "WORLD_COOK"), 4, true, 102, -20, 5, 0, 80, "guards", "idle").ToArray());
        await c.Until(() => Of("0:0:-1") == street && Of("4:1:-1") == ScriptClient.Show(One(new MpWriter().Array(1), 2, false, 130, -20, 5, 0, 250, pitch: 10, solid: false).ToArray()), "they are not there: " + Of("0:0:-1") + "\n" + Of("4:1:-1") + "\n" + All());
        Assert.True(Said("bad\t0\t0\tfalse"), All());

        Do("/wear");
        await c.Until(() => Said("wear\ttrue\t0\t0") && c.State(mine, ScriptWorld.WornKey) == ScriptClient.Show(
            new MpWriter().Array(1).Array(9).Int(5).Int(M).Text("57005").Number(0.1).Number(0).Number(0).Number(0).Number(90).Number(0).ToArray()), "nobody carries it: " + c.State(mine, ScriptWorld.WornKey) + "\n" + All());
        Do("/thief");
        Do("/move");
        await c.Until(() => Said("tried") && Said("moved\ttrue\tvector3(300") && Of("0:2:0") == ScriptClient.Show(One(new MpWriter().Array(1), 1, false, 300, 0, 6, 45, 120).ToArray()), "it did not move: " + Of("0:2:0") + "\n" + All());
        Do("/less");
        await c.Until(() => Said("less\ttrue\tfalse\ttrue\tnil") && c.State(mine, ScriptWorld.WornKey) == "c0", "it stays: " + All());
        Do("/full");
        await c.Until(() => Said("fit\t8"), All());

        Do("/boot");
        await c.Until(() => Said("\ttrue") && Said("car\t"), All());
        string car = log.First(l => l.Contains("car\t") && l.EndsWith("true")).Split('\t')[^2];
        await c.Until(() => c.State(ScriptWorld.EntityBag + car, ScriptWorld.WornKey)?.Length > 2, "the vehicle does not carry it: " + All());
        Do("/noboot");

        Do("/fire");
        string both = ScriptClient.Show(new MpWriter().Array(2).Array(6).Int(15).Number(100).Number(0).Number(5).Int(25).Bool(true).Array(6).Int(16).Number(1).Number(2).Number(3).Int(0).Bool(false).ToArray());
        await c.Until(() => Said("fire\ttrue\ttrue") && Global(ScriptWorld.FiresKey) == both, "there is no fire: " + Global(ScriptWorld.FiresKey) + "\n" + All());
        ScriptClient late = await ScriptClient.EnterAsync(srv, "q", "Q");
        await late.Until(() => late.State(ScriptWorld.GlobalBag, ScriptWorld.FiresKey) == both && late.State(mine, ScriptWorld.WornKey)?.Length > 2 && late.State(ScriptWorld.GlobalBag, ScriptWorld.PlacedKey + ":0:2:0")?.Length > 2, "who comes later does not have them");
        srv.Host.ScriptWorld!.Skip(TimeSpan.FromSeconds(61));
        await c.Until(() => Global(ScriptWorld.FiresKey) == ScriptClient.Show(new MpWriter().Array(1).Array(6).Int(16).Number(1).Number(2).Number(3).Int(0).Bool(false).ToArray()), "it goes on burning: " + Global(ScriptWorld.FiresKey));

        // What the game of a player says that hangs from their own body: only a few things, and near it.
        static byte[] Held(double away, int many = 1)
        {
            MpWriter w = new MpWriter().Array(many);
            for (int i = 0; i < many; i++) w.Array(8).Int(M).Text("22798").Number(away).Number(0).Number(0).Number(0).Number(90).Number(0);
            return w.ToArray();
        }
        foreach (byte[] bad in new[] { Held(50), Held(0.1, 7), new MpWriter().Array(1).Int(3).ToArray() }) c.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, mine, ScriptWorld.HeldKey) { Data = bad });
        c.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, mine, ScriptWorld.WornKey) { Data = Held(0.1) });
        c.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, mine, ScriptWorld.HeldKey) { Data = Held(0.1) });
        await c.Quiet();
        await late.Until(() => late.State(mine, ScriptWorld.HeldKey) is not null, "the others do not see what hangs from a player");
        Assert.Equal(ScriptClient.Show(Held(0.1)), late.State(mine, ScriptWorld.HeldKey));

        srv.Host.SetResourceRunning("a", false);
        await c.Until(() => new[] { Of("0:0:-1"), Of("4:1:-1"), Of("0:2:0"), Global(ScriptWorld.FiresKey), c.State(mine, ScriptWorld.WornKey) }.All(v => v == "c0"), "what a resource placed stays without it");
    }
}
