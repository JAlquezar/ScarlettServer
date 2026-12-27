using System.IO;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What the scripts of the server may do with the money of a player.</summary>
public sealed class ScriptMoneyTests
{
    private readonly List<string> _log = [];
    private async Task Say(string text)
    {
        for (int i = 0; i < 300; i++) { lock (_log) if (_log.Any(l => l.Contains(text))) return; await Task.Delay(15); }
        lock (_log) Assert.Fail($"'{text}' was not said:\n{string.Join("\n", _log)}");
    }

    private UdpTestServer Open(string script) => new(null, host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        string dir = Directory.CreateDirectory(Path.Combine(host.Resources.DirectoryPath, "till")).FullName;
        File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
        File.WriteAllText(Path.Combine(dir, "s.lua"), script);
        host.Players.UpsertOnJoin("a", "Ana", null, null, "127.0.0.1");
        host.Players.SetMoney("a", 300, 500);
    });

    [Fact]
    public async Task Take_UsesTheCashAndThenTheBank_AndIsAllOrNothing()
    {
        await using UdpTestServer srv = Open("""
            RegisterCommand('till', function(_, args)
                local who = tonumber(args[1])
                print('first', TakePlayerMoney(who, 450, 'a car'), GetPlayerMoney(who))
                print('again', TakePlayerMoney(who, 450, 'a car'), GetPlayerMoney(who))
                print('given', GivePlayerMoney(who, 50, 'a prize'), GetPlayerMoney(who))
            end)
            """);
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        ConsoleCommandProcessor.TryExecute($"/till {a.Number}", srv.Host, srv.Config);
        await Say("first\ttrue\t0\t350");
        await Say("again\tfalse\t0\t350");
        await Say("given\ttrue\t50\t350");
        Assert.Equal((50L, 350L), (srv.Host.Players.GetById("a")!.Stats.Money, srv.Host.Players.GetById("a")!.Stats.Bank));
    }

    [Fact]
    public async Task BadAmounts_AndUnknownPlayers_MoveNothing()
    {
        await using UdpTestServer srv = Open("""
            RegisterCommand('till', function(_, args)
                local who, bad = tonumber(args[1]), 0
                for _, amount in ipairs({ 0, -5, 1.5, 2000000000, 0/0, 'x' }) do
                    if not pcall(GivePlayerMoney, who, amount) then bad = bad + 1 end
                    if not pcall(TakePlayerMoney, who, amount) then bad = bad + 1 end
                end
                print('refused', bad, 'nobody', GivePlayerMoney(999, 5), select('#', GetPlayerMoney(999)))
            end)
            """);
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        ConsoleCommandProcessor.TryExecute($"/till {a.Number}", srv.Host, srv.Config);
        await Say("refused\t12\tnobody\tfalse\t0");
        Assert.Equal(800, srv.Host.Players.GetById("a")!.Stats.Money + srv.Host.Players.GetById("a")!.Stats.Bank);
    }
}
