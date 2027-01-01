using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;
using static ScarlettServer.Tests.UdpTestServer;

namespace ScarlettServer.Tests;

/// <summary>The cars that a resource leaves in the world and that only exist while somebody is near.</summary>
public sealed class ParkedVehicleScriptTests
{
    private readonly List<string> _log = [];
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private async Task Say(string text) { for (int i = 0; i < 300 && !Said(text); i++) await Task.Delay(15); lock (_log) Assert.True(_log.Any(l => l.Contains(text)), $"'{text}' was not said:\n{string.Join("\n", _log)}"); }

    private UdpTestServer Open(string script) => new(c => c.EntityAuthority = "vehicles", host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        string dir = Path.Combine(host.Resources.DirectoryPath, "a");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
        File.WriteAllText(Path.Combine(dir, "s.lua"), script);
    });

    [Fact]
    public async Task TheyComeAndGoWithThePlayers_AndTheOneThatSomebodyTakesIsTheirs()
    {
        await using UdpTestServer srv = Open("""
            spot = ScarlettParkVehicle(0x1234567890ABCDEF, 100.0, 0.0, 0.0, 90.0, { plate = 'PARK 1', fuel = 40, locked = true, refill = 60 })
            far = ScarlettParkVehicle(0x1234567890ABCDEF, vector3(5000.0, 0.0, 0.0), 0.0)
            print('spots', spot > 0, far > 0, far ~= spot, ScarlettGetParkedVehicle(spot))
            AddEventHandler('scarlett:parkedVehicleTaken', function(which, car, who) print('taken', which == spot, DoesEntityExist(car), who) end)
            RegisterCommand('look', function()
                local car = ScarlettGetParkedVehicle(spot)
                print('look', car ~= 0, GetVehicleNumberPlateText(car), math.floor(GetVehicleFuelLevel(car) + 0.5), GetVehicleDoorLockStatus(car), ScarlettGetParkedVehicle(far))
            end)
            RegisterCommand('unpark', function() print('unpark', ScarlettUnparkVehicle(spot), ScarlettUnparkVehicle(spot), ScarlettGetParkedVehicle(spot)) end)
            """);
        bool Run(string line) => ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config);
        EntityRegistry cars = srv.Relay.Entities;
        await Say("spots\ttrue\ttrue\ttrue\t0");
        await Task.Delay(300);
        Assert.Equal(0, cars.Count);  // nobody is there

        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        var mine = new EntityClient("p") { CreateDelayMs = 30 };
        c.Other = t => mine.OnMessage(t, Environment.TickCount64);
        double x = 0;
        uint sequence = 0, seat = 0;
        c.Extra = () => [.. mine.Step(Environment.TickCount64), (Movement("p", ++sequence, x, car: seat), false)];
        Run("/entities all");  // its game hears the offer
        await c.Until(() => mine.Mode == EntityAuthorityMode.All, "the registry was not offered");
        await c.Until(() => cars.Count == 1, "it did not appear", 8000);
        Run("/look");
        await Say("look\ttrue\tPARK 1\t40\t2\t0");

        x = 1000;
        await c.Until(() => cars.Count == 0, "it stays with nobody near");
        x = 95;
        await c.Until(() => cars.Count == 1, "it did not come back");
        uint car = cars.GetAll().Single().NetId;
        await c.Until(() => mine.Owns(car), "nobody takes care of it");
        seat = car;
        await c.Until(() => Said("taken\ttrue\ttrue\t" + c.Number), "nobody said that it was taken");
        Assert.True(cars.TryGet(car, out EntityView taken));
        Assert.Equal(Snet2EntityOrigin.Player, taken.Origin);

        // Its place is filled again when some time has passed and nobody is looking.
        seat = 0;
        srv.Host.ScriptWorld!.Skip(TimeSpan.FromSeconds(61));
        await c.Quiet(1300);
        Assert.Equal(1, cars.Count);
        x = 250;
        await c.Quiet(1300);
        Assert.Equal(1, cars.Count);  // the other one is still in the place
        cars.Remove(car);
        await c.Until(() => cars.Count == 1, "its place was not filled again");
        Assert.NotEqual(car, cars.GetAll().Single().NetId);
        Run("/unpark");
        await Say("unpark\ttrue\tfalse\t0");
        await c.Until(() => cars.Count == 0, "it stays without its place");
        x = 5000;
        await c.Until(() => cars.Count == 1, "the other place");
        Run("/resource stop a");
        await c.Until(() => cars.Count == 0, "they stay without their resource");
        lock (_log) Assert.DoesNotContain(_log, l => l.Contains("[ERROR]"));
    }
}
