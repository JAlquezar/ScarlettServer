using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The paint and the parts of a vehicle: whoever moves it says them, the server keeps them, and a script can read them and give them back.</summary>
public sealed class VehicleLookTests
{
    private const ulong Model = 0xABCDEF0123456789;
    private static readonly uint[] Factory = [0x11111111, 0x22222222, 0x33333333], Tuned = [0x11111111, 0x44444444, 0x33333333, 0x55555555];

    /// <summary>As ScarlettNet.cpp writes it, and as it is kept: the preset first, and then each part.</summary>
    private static string Says(string id, uint car, params uint[] parts) => $"VEH_LOOK:{id}|0x{car:x8}|{(parts.Length == 0 ? "none" : "b64:" + Convert.ToBase64String(Bytes(parts)))}|7";
    private static byte[] Bytes(params uint[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
    private static byte[] Look(params uint[] parts) => Bytes([7, .. parts]);

    private static async Task<(UdpTestServer Server, Snet2UdpClient Ana, Snet2UdpClient Bea, uint Car)> DriveAsync()
    {
        var srv = new UdpTestServer(c => c.EntityAuthority = "vehicles");
        Snet2UdpClient ana = await srv.EnterAsync("ana", "Ana"), bea = await srv.EnterAsync("bea", "Bea", 5);
        long now = Environment.TickCount64;
        srv.Relay.Entities.UpdatePeer(new EntityPeerUpdate("ana", 0, 0, 0, 0, -1, 0, Capable: true), now);
        srv.Relay.Entities.HandleSpawn("ana", new Snet2EntitySpawnReq { RequestId = 1, Kind = Snet2EntityKind.Vehicle, Origin = Snet2EntityOrigin.Player, ModelHash = Model, X = 2, Health = 900 }, now);
        EntityView car = Assert.Single(srv.Relay.Entities.GetAll());
        Assert.Equal("ana", car.Owner);
        return (srv, ana, bea, car.NetId);
    }

    private static async Task<bool> Until(Func<bool> that, int ms = 3000)
    {
        for (long end = Environment.TickCount64 + ms; !that(); await Task.Delay(20)) if (Environment.TickCount64 > end) return false;
        return true;
    }

    [Fact]
    public async Task WhatItsDriverPutsOnIt_IsKept_AndNobodyElseCanPaintIt()
    {
        (UdpTestServer srv, Snet2UdpClient ana, Snet2UdpClient bea, uint car) = await DriveAsync();
        await using var _ = srv;
        EntityRegistry all = srv.Relay.Entities;
        Assert.Empty(all.LookOf(car));
        await ana.SendTextAsync(Says("ana", car, Factory));
        Assert.True(await Until(() => all.LookOf(car).SequenceEqual(Look(Factory))), Convert.ToHexString(all.LookOf(car)));
        await ana.SendTextAsync(Says("ana", car, Tuned));
        Assert.True(await Until(() => all.LookOf(car).SequenceEqual(Look(Tuned))), Convert.ToHexString(all.LookOf(car)));
        Assert.Contains(await UdpTestServer.CollectText(bea), t => t == Says("ana", car, Tuned));

        // A car that the game is still making says for a moment that it has nothing. And nobody paints the car of another one.
        await ana.SendTextAsync(Says("ana", car));
        await bea.SendTextAsync(Says("bea", car, Factory));
        Assert.DoesNotContain(await UdpTestServer.CollectText(ana), t => t.StartsWith("VEH_LOOK:", StringComparison.Ordinal));
        Assert.Equal(Look(Tuned), all.LookOf(car));
        foreach (string odd in new[] { "b64:???", "b64:AAA=", "b64:" + Convert.ToBase64String(new byte[4000]), "zz+yy" })
            await ana.SendTextAsync($"VEH_LOOK:ana|0x{car:x8}|{odd}|0");
        await Task.Delay(200);
        Assert.Equal(Look(Tuned), all.LookOf(car));

        // Whoever comes later, and the server that starts again, have it as it is now.
        all.UpdatePeer(new EntityPeerUpdate("ana", 0, 2, 0, 0, 0, car, Capable: true), Environment.TickCount64);
        Assert.Equal(Look(Tuned), Assert.Single(all.Parked(Environment.TickCount64, DateTimeOffset.UtcNow), p => p.NetId == car).Car.Look);
    }

    [Fact]
    public async Task AScript_ReadsIt_AndGivesItToAnother()
    {
        await using var s = new OfficialScript("scarlett-garage", prepare: host =>
        {
            string folder = Path.Combine(host.Resources.DirectoryPath, "paint");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
            File.WriteAllText(Path.Combine(folder, "s.lua"), """
                RegisterCommand('two', function()
                    one, other = CreateVehicle('sultan', 2.0, 0.0, 0.0, 0.0), CreateVehicle('sultan', 8.0, 0.0, 0.0, 0.0)
                    print('empty', ScarlettGetVehicleLook(one), ScarlettGetVehicleLook(99))
                end)
                RegisterCommand('copy', function()
                    print('copied', ScarlettSetVehicleLook(other, ScarlettGetVehicleLook(one)), ScarlettGetVehicleLook(other) == ScarlettGetVehicleLook(one))
                    print('wrong', ScarlettSetVehicleLook(other, 'hello'), ScarlettSetVehicleLook(other, ''), ScarlettSetVehicleLook(99, ScarlettGetVehicleLook(one)))
                end)
                """);
        });
        ScriptClient ana = await s.EnterAsync("ana", "Ana");
        List<string> texts = [];
        ana.Other = t => texts.Add(UdpTestServer.Text(t));
        s.Do("/two");
        Assert.True(await Until(() => s.Log.Any(l => l.Contains("empty\tnil\tnil"))), string.Join("\n", s.Log.TakeLast(5)));
        uint[] cars = [.. s.Server.Relay.Entities.GetAll().OrderBy(e => e.X).Select(e => e.NetId)];
        Assert.True(s.Server.Relay.Entities.SetLook(cars[0], Look(Tuned)));
        s.Do("/copy");
        Assert.True(await Until(() => s.Log.Any(l => l.Contains("copied\ttrue\ttrue"))), string.Join("\n", s.Log.TakeLast(5)));
        Assert.True(await Until(() => s.Log.Any(l => l.Contains("wrong\tfalse\tfalse\tfalse"))), string.Join("\n", s.Log.TakeLast(5)));
        Assert.Equal(Look(Tuned), s.Server.Relay.Entities.LookOf(cars[1]));
        // The games that already have that car are told, in the same way as when its driver changes it.
        await ana.Until(() => texts.Contains(Says("scarlett", cars[1], Tuned)), "the games were not told");
    }
}
