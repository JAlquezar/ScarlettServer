using System.Globalization;
using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What the characters of a resource do: the server keeps it, the game that moves each one does it, and another one goes on with it.</summary>
public sealed class PedTasksTests
{
    private const string Manifest = "fx_version 'cerulean'\ngame 'gta6'\nscarlett_dialect 'fivem'\nserver_script 's.lua'\n";
    private const string Script = """
        AddEventHandler('scarlett:task', function(_, what, step, word, why) print('told', what, step, word, why) end)
        local function answer(...) print('answer', ScarlettPedTasks(ped, ...)) end
        RegisterCommand('twalk', function() answer({ { go = vector3(140.0, 0.0, 0.0) }, { go = vector3(180.0, 0.0, 0.0), run = true }, { stay = 300 } }) end)
        RegisterCommand('tstay', function() answer({ stay = 400 }) end)
        RegisterCommand('tround', function() answer({ { look = vector3(0.0, 0.0, 0.0), ms = 200 }, { stay = 200 } }, { loop = true }) end)
        RegisterCommand('tguard', function(_, a) answer({ protect = GetPlayerPed(a[1]), ride = true }) end)
        RegisterCommand('tdrive', function() answer({ drive = vector3(900.0, 0.0, 0.0), car = car, speed = 20.0 }) end)
        RegisterCommand('tslow', function() answer({ go = vector3(900.0, 0.0, 0.0), ms = 300 }) end)
        RegisterCommand('tnone', function() answer({}) end)
        RegisterCommand('tnow', function() print('now', ScarlettGetPedTask(ped)) end)
        RegisterCommand('tclear', function() ClearPedTasks(ped) end)
        RegisterCommand('tgun', function() GiveWeaponToPed(ped, 'WEAPON_PISTOL', 90, false, true) end)
        RegisterCommand('tgone', function() DeleteEntity(car) end)
        RegisterCommand('tfivem', function(_, a)
            TaskGoToCoordAnyMeans(ped, 1.5, 2.0, 3.0, 2.0, 0, false, 786603, 0.0)
            TaskGoToCoordAnyMeans(GetPlayerPed(a[1]), 1.5, 2.0, 3.0, 2.0, 0, false, 786603, 0.0)
            print('stage', GetPedScriptTaskCommand(ped) == GetHashKey('SCRIPT_TASK_GO_TO_COORD_ANY_MEANS'), GetPedScriptTaskStage(ped))
            TaskWanderStandard(GetPlayerPed(a[1]), 10.0, 10)
        end)
        RegisterCommand('twrong', function()
            for _, step in ipairs({ { dance = true }, { go = 5 }, { go = ped }, { go = vector3(1.0, 2.0, 3.0), speed = 9.0 }, { drive = vector3(1.0, 2.0, 3.0) }, { drive = vector3(1.0, 2.0, 3.0), car = ped }, { enter = 12345 },
                { protect = vector3(1.0, 2.0, 3.0) }, { go = vector3(1.0, 2.0, 3.0), stay = true }, { speed = 2.0 }, { clip = 'one' }, { go = vector3(1.0, 2.0, 3.0), near = 0.0 }, 'go' }) do print('wrong', ScarlettPedTasks(ped, { step })) end
            local many = {}
            for i = 1, 33 do many[i] = { stay = 1000 } end
            print('many', ScarlettPedTasks(ped, many))
            print('car', ScarlettPedTasks(car, { stay = true }))
        end)
        CreateThread(function()
            ped, car = CreatePed(4, 0xE35F4C932B2E9C3F, 100.0, 0.0, 0.0, 0.0), CreateVehicle(0xE35F4C932B2E9C3F, 110.0, 0.0, 0.0, 0.0)
            while not DoesEntityExist(ped) or not DoesEntityExist(car) do Wait(0) end
            print('ready', NetworkGetNetworkIdFromEntity(ped), NetworkGetNetworkIdFromEntity(car))
        end)
        """;

    private uint _ped, _car;

    private async Task<CoreBench> OpenAsync(Action<ServerConfig>? configure = null)
    {
        CoreBench s = new("tasks", c => { c.EntityAuthority = "all"; configure?.Invoke(c); }, ("tasks/fxmanifest.lua", Manifest), ("tasks/s.lua", Script));
        await s.Say("ready\t");
        string[] said = s.Log.Last(l => l.Contains("ready\t")).Split('\t');
        (_ped, _car) = (uint.Parse(said[1], CultureInfo.InvariantCulture), uint.Parse(said[2], CultureInfo.InvariantCulture));
        return s;
    }

    private sealed class Game(string id) { public EntityClient Entities { get; } = new(id) { CreateDelayMs = 0 }; public CoreBench.Person Who = null!; public ScriptClient Client => Who.Client; }

    private static async Task<Game> EnterAsync(CoreBench s, string id, double x)
    {
        var g = new Game(id);
        g.Who = await s.EnterAsync(id, id, x, game: g.Entities);
        return g;
    }

    private string Bag => ScriptWorld.EntityBag + _ped.ToString(CultureInfo.InvariantCulture);
    private string? Sees(Game g, string key) => g.Client.State(Bag, key);
    private void Says(Game g, long series, long done, bool well = true, string why = "") => g.Client.Emit(ScriptWorld.TaskSaidEvent, new MpWriter().Array(5).Int(_ped).Int(series).Int(done).Bool(well).Text(why));
    private static string Steps(int series, int marks, params PedTaskStep[] steps) => ScriptClient.Show(PedTaskStep.Write(series, marks, steps));
    private static int Times(CoreBench s, string text) => s.Log.Count(l => l.Contains(text));

    /// <summary>The same bytes are in selfcheck_scripts.cpp of ScarlettLauncher ("tasks: the list of the server").</summary>
    [Fact]
    public void TheList_TravelsAsTheGameReadsIt() =>
        Assert.Equal("930701939c01fc00cb0000000000000000cb0000000000000000cb0000000000000000cb4000000000000000cb3ff80000000000000000a0a09c02004dcb3ff8000000000000cbc000000000000000cb4008000000000000cb402e000000000000"
            + "cb40200000000000000000a0a09c0d0000cb0000000000000000cb0000000000000000cb0000000000000000cb0000000000000000cb000000000000000001d101f4a161a162",
            Steps(7, 1, new(PedTask.Go, -4, Speed: 2, Near: 1.5), new(PedTask.Drive, Car: 77, X: 1.5, Y: -2, Z: 3, Speed: 15, Near: 8), new(PedTask.Clip, Number: 1, Ms: 500, Name: "a", Clip: "b")));

    [Fact]
    public async Task WhoeverTakesOver_GoesOnWhereItWas()
    {
        await using CoreBench s = await OpenAsync();
        Game a = await EnterAsync(s, "a", 100), b = await EnterAsync(s, "b", 130);
        Assert.True(await s.Until(() => a.Entities.Owns(_ped) && b.Entities.Copies.TryGetValue(_ped, out EntityClient.Copy? c) && c.Ready, 8000), "nobody moves it");
        s.Do("/twalk");
        await s.Say("answer\ttrue");
        string list = Steps(1, 0, new(PedTask.Go, X: 140, Speed: 1, Near: 1.5), new(PedTask.Go, X: 180, Speed: 2, Near: 1.5), new(PedTask.Stay, Ms: 300));
        Assert.True(await s.Until(() => Sees(a, ScriptWorld.TasksKey) == list && Sees(b, ScriptWorld.TasksKey) == list), "the games do not know what it does");

        // It is not there yet, the other one does not move it, and that is not the step that it is in.
        Says(a, 1, 0);
        Says(b, 1, 0);
        await s.Quiet();
        a.Entities.SetPose(_ped, 139, 0, 0, 0, 0, 0);
        Says(a, 1, 1);
        Says(a, 9, 0);
        await s.Quiet(600);
        Assert.Equal(0, Times(s, "told\t"));
        Says(b, 1, 0);
        await s.Quiet();
        Assert.Equal(0, Times(s, "told\t"));
        Says(a, 1, 0);
        Says(a, 1, 0);
        await s.Say("told\tstep\t1\tgo\tnil");
        Assert.True(await s.Until(() => Sees(b, ScriptWorld.TaskStepKey) == ScriptClient.Show(new MpWriter().Array(2).Int(1).Int(1).ToArray())), "the other one does not know where it is");
        s.Do("/tnow");
        await s.Say("now\tgo\t2\t3");

        // Who moved it leaves half way.
        s.Forget(a.Who);
        s.Server.Relay.DisconnectPlayer("a", "test");
        Assert.True(await s.Until(() => b.Entities.Owns(_ped), 8000), "nobody takes it over");
        b.Entities.SetPose(_ped, 179, 0, 0, 0, 0, 0);
        await s.Quiet(600);
        Says(b, 1, 1);
        await s.Say("told\tstep\t2\tgo\tnil");
        await s.Say("told\tdone\t3\tstay\tnil");
        Assert.True(await s.Until(() => Sees(b, ScriptWorld.TasksKey) == "c0" && Sees(b, ScriptWorld.TaskStepKey) == "c0"), "it goes on with what was over");
        Assert.Equal(3, Times(s, "told\t"));
    }

    [Fact]
    public async Task WithNobodyNear_ItWaits_AndAlsoWhileItIsOff()
    {
        await using CoreBench s = await OpenAsync();
        s.Do("/tstay");
        await s.Say("answer\ttrue");
        await s.Quiet(1000);
        Assert.Equal(0, Times(s, "told\t"));
        s.Do("/fullsync tasks off");
        Game a = await EnterAsync(s, "a", 100);
        Assert.True(await s.Until(() => a.Entities.Owns(_ped), 8000), "nobody moves it");
        await s.Quiet(1000);
        Assert.Equal(0, Times(s, "told\t"));
        Assert.Equal(Steps(1, 0, new PedTaskStep(PedTask.Stay, Ms: 400)), Sees(a, ScriptWorld.TasksKey));
        s.Do("/fullsync tasks on");
        await s.Say("told\tdone\t1\tstay\tnil");

        // A round goes on until somebody stops it, and that is not told.
        s.Do("/tround");
        Assert.True(await s.Until(() => Times(s, "told\tstep\t1\tlook") >= 2 && Times(s, "told\tstep\t2\tstay") >= 1, 6000), "the round is over");
        s.Do("/tclear");
        Assert.True(await s.Until(() => Sees(a, ScriptWorld.TasksKey) == "c0"), "it goes on");
        int told = Times(s, "told\t");
        await s.Quiet(700);
        Assert.Equal(told, Times(s, "told\t"));
        s.Do("/tnow");
        await s.Say("now\tnil");

        s.Do("/tslow");
        await s.Say("told\tfailed\t1\tgo\ttime");
        s.Do("/tstay");
        s.Do("/tnone");
        await s.Quiet(700);
        Assert.Equal(told + 1, Times(s, "told\t"));
    }

    [Fact]
    public async Task WhatTheGameCannotDo_WhatIsGone_AndADeath_AreTold()
    {
        await using CoreBench s = await OpenAsync();
        Game a = await EnterAsync(s, "a", 100);
        Assert.True(await s.Until(() => a.Entities.Owns(_ped) && a.Entities.Owns(_car), 8000), "nobody moves it");
        s.Do("/twalk");
        await s.Say("answer\ttrue");
        Says(a, 1, 0, well: false, why: "a word that no game says");
        await s.Say("told\tfailed\t1\tgo\tblocked");
        s.Do("/tdrive");
        Assert.True(await s.Until(() => Sees(a, ScriptWorld.TasksKey) == Steps(2, 0, new PedTaskStep(PedTask.Drive, Car: _car, X: 900, Speed: 20, Near: 8))), "it does not drive");
        Says(a, 2, 0, well: false, why: "seat");
        await s.Say("told\tfailed\t1\tdrive\tseat");
        s.Do("/tdrive");
        s.Do("/tgone");
        await s.Say("told\tfailed\t1\tdrive\tgone");

        s.Do("/tgun");
        Assert.True(await s.Until(() => Sees(a, ScriptWorld.ArmedKey) == ScriptClient.Show(new MpWriter().Array(2).Text("WEAPON_PISTOL").Int(90).ToArray())), "it has no weapon");
        // Only the server says any of it.
        a.Client.Send(new ScriptMessage(ScriptMessageKind.ClientBagSet, Bag, ScriptWorld.TaskFoeKey) { Data = new MpWriter().Int(5).ToArray() });
        s.Do("/tstay");
        await s.Say("told\tdone\t1\tstay");
        Assert.Null(Sees(a, ScriptWorld.TaskFoeKey));

        s.Do("/twalk");
        a.Entities.Copies[_ped].Health = 0;
        Assert.True(await s.Until(() => Times(s, "told\tdead\t1\tgo\tnil") == 1, 8000), "nobody knows that it died");
    }

    [Fact]
    public async Task WhoProtectsSomebody_IsMovedByTheirGame_AndGoesForWhoeverHitsThem()
    {
        await using CoreBench s = await OpenAsync();
        Game a = await EnterAsync(s, "a", 100), b = await EnterAsync(s, "b", 130);
        Assert.True(await s.Until(() => a.Entities.Owns(_ped) && b.Entities.Copies.TryGetValue(_ped, out EntityClient.Copy? c) && c.Ready, 8000), "nobody moves it");
        s.Do($"/tguard {b.Who.Number}");
        Assert.True(await s.Until(() => Sees(b, ScriptWorld.TasksKey) == Steps(1, 0, new PedTaskStep(PedTask.Protect, -b.Who.Number, Near: 2.5, Number: 1))), "it protects nobody");
        Assert.True(await s.Until(() => b.Entities.Owns(_ped), 8000), "the game of whoever it protects does not move it");
        s.Server.Host.ScriptWorld!.PlayerHurt("b", "a");
        Assert.True(await s.Until(() => Sees(b, ScriptWorld.TaskFoeKey) == ScriptClient.Show(new MpWriter().Int(-a.Who.Number).ToArray())), "it does not defend them");
        s.Forget(a.Who);
        s.Server.Relay.DisconnectPlayer("a", "test");
        Assert.True(await s.Until(() => Sees(b, ScriptWorld.TaskFoeKey) == "c0", 8000), "it goes on looking for somebody who left");
        s.Do("/tnow");
        await s.Say("now\tprotect\t1\t1");
    }

    [Fact]
    public async Task TheNamesOfFiveM_AreAListOfOne_AndWhatMakesNoSenseIsRefused()
    {
        await using CoreBench s = await OpenAsync();
        Game a = await EnterAsync(s, "a", 100);
        Assert.True(await s.Until(() => a.Entities.Owns(_ped), 8000), "nobody moves it");
        s.Do($"/tfivem {a.Who.Number}");
        await s.Say("stage\ttrue\t1");
        Assert.True(await s.Until(() => Sees(a, ScriptWorld.TasksKey) == Steps(1, 0, new PedTaskStep(PedTask.Go, X: 1.5, Y: 2, Z: 3, Speed: 2, Near: 1.5))), "it goes nowhere");
        Assert.Single(a.Client.Of(ScriptMessageKind.Event), e => e.Name == ScriptWorld.OrderEvent);  // the one of the player, and the other one is not for them
        await s.Say("TaskWanderStandard: it is only for the characters that are not of a player");

        s.Do("/twrong");
        await s.Say("car\tfalse\tthere is no such character");
        await s.Say("many\tfalse\t32 steps for each character");
        string[] wrong = [.. s.Log.Where(l => l.Contains("wrong\t")).Select(l => l[(l.IndexOf("wrong\t", StringComparison.Ordinal) + 6)..])];
        Assert.Equal([
            "'dance' is not something that a character does", "there is nobody with that number", "it cannot do that with itself", "that speed is too much, or nothing", "there is no vehicle with that number",
            "there is no vehicle with that number", "there is no vehicle with that number", "'protect' needs somebody", "'stay' and 'go' are two steps", "it does not say what to do", "a clip is { 'dictionary', 'clip' }",
            "the distance goes from 0.5 to 500 metres", "a step is a table like { go = vector3(0.0, 0.0, 0.0) }"], wrong.Select(w => w.Replace("false\tstep 1: ", "").Replace("'go' and 'stay'", "'stay' and 'go'")));
        Assert.Equal(Steps(1, 0, new PedTaskStep(PedTask.Go, X: 1.5, Y: 2, Z: 3, Speed: 2, Near: 1.5)), Sees(a, ScriptWorld.TasksKey));
    }

    /// <summary>bazaar/scarlett-escort: it goes with whoever called it, waits when it is told, and leaves with them.</summary>
    [Fact]
    public async Task AnEscort_GoesWithWhoeverCalledIt()
    {
        string folder = Path.Combine(OfficialScript.Repo, "bazaar", "scarlett-escort");
        await using CoreBench s = new("scarlett", c => c.EntityAuthority = "all", [.. Directory.GetFiles(folder).Select(f => ("scarlett-escort/" + Path.GetFileName(f), File.ReadAllText(f)))]);
        Game a = await EnterAsync(s, "a", 100);
        await a.Who.Told("You have no escort", "escort stay");
        await a.Who.Told("Your escort is here", "escort");
        Assert.True(await s.Until(() => a.Entities.Copies.Count != 0, 8000), "nobody came");
        _ped = a.Entities.Copies.Keys.Single();
        Assert.True(await s.Until(() => Sees(a, ScriptWorld.TasksKey) == Steps(1, 0, new PedTaskStep(PedTask.Protect, -a.Who.Number, Near: 2.5, Number: 1))), "it does not protect them");
        Assert.True(await s.Until(() => Sees(a, ScriptWorld.ArmedKey) is { } gun && gun != "c0" && a.Entities.Owns(_ped), 8000), "it has no weapon, or nobody moves it");
        await a.Who.Told("waits here", "escort stay");
        Assert.True(await s.Until(() => Sees(a, ScriptWorld.TasksKey) == Steps(2, 0, new PedTaskStep(PedTask.Stay))), "it goes on behind them");
        await a.Who.Told("comes with you", "escort come");

        // It is left behind: it comes back beside them, and it is another body.
        uint first = _ped;
        a.Entities.SetPose(first, 400, 0, 0, 0, 0, 0);
        Assert.True(await s.Until(() => a.Entities.Copies.Keys.Any(id => id != first) && !a.Entities.Copies.ContainsKey(first), 15000), "it was left behind");
        await a.Who.Told("goes away", "escort");
        Assert.True(await s.Until(() => a.Entities.Copies.Count == 0), "it is still there");
        Assert.Empty(s.Complaints);
    }
}
