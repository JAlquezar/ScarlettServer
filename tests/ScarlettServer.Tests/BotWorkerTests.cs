using System.IO;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A bot that cannot begin says so and tries again; and the one before it does not take its session away.</summary>
public sealed class BotWorkerTests
{
    private static BotSpawnRequest Request(string name) => new(name, BotBehavior.FootOrbit, "banshee", "none", 4.0, 0.02);
    private static async Task Until(Func<bool> done, string why, int ms = 5000)
    {
        for (long end = Environment.TickCount64 + ms; !done(); await Task.Delay(20)) Assert.True(Environment.TickCount64 < end, why);
    }

    [Fact]
    public async Task WhatFailsBeforeTheFirstPacket_IsInTheLog_AndItTriesAgain()
    {
        var log = new List<string>();
        int refuse = 2;
        await using var srv = new UdpTestServer(null, host => host.Log += line =>
        {
            lock (log) log.Add(line);
            // The line that says where it goes is written before its loop: the first two times, something there fails.
            if (line.Contains("-> UDP :") && Interlocked.Decrement(ref refuse) >= 0) throw new IOException("the disk is busy");
        });
        BotInstanceInfo bot = srv.Host.Bot.SpawnBot(srv.Host, srv.Config, Request("Slow"))!;
        await Until(() => srv.Host.Bot.GetActiveBots().Single(b => b.BotId == bot.BotId).PacketsSent >= 3, "it never began");
        lock (log) Assert.Equal(1, log.Count(l => l.Contains("WARN") && l.Contains("the disk is busy")));  // said once, not each time
    }

    [Fact]
    public async Task OneThatTakesTheNameOfAnother_KeepsItsSession()
    {
        await using var srv = new UdpTestServer(null, _ => { });
        long Sent(string id) => srv.Host.Bot.GetActiveBots().Single(b => b.BotId == id).PacketsSent;
        const string Id = "scarlett-bot-1";
        srv.Host.Bot.SpawnBot(srv.Host, srv.Config, Request("First"), Id);
        await Until(() => Sent(Id) >= 3, "the first one never began");
        for (int i = 0; i < 12; i++)
        {
            srv.Host.Bot.SpawnBot(srv.Host, srv.Config, Request($"Next{i}"), Id);
            await Until(() => Sent(Id) >= 3, $"number {i} was left without its session");
        }
    }
}
