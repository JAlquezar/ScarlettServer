using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Players at the door: playerConnecting, its deferrals and its forms, and who each player is for the rules.</summary>
public sealed class DoorTests
{
    private readonly List<string> _log = [];
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text)); }
    private async Task Say(string text)
    {
        for (int i = 0; i < 300 && !Said(text); i++) await Task.Delay(15);
        lock (_log) Assert.True(_log.Any(l => l.Contains(text)), $"'{text}' was not said:\n{string.Join('\n', _log)}");
    }

    private UdpTestServer Open(params (string Path, string Content)[] files) => new(null, prepare: host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        foreach ((string path, string content) in files)
        {
            string full = Path.Combine(host.Resources.DirectoryPath, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
    });

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Read(Task<HttpResponseMessage> call)
    {
        using HttpResponseMessage res = await call;
        return (res.StatusCode, JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement);
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> Join(UdpTestServer srv, string id, bool canWait = true) =>
        Read(srv.Http.JoinAsync(new { playerId = id, playerName = "Ana", canWait }));

    private static Task<(HttpStatusCode Status, JsonElement Body)> Ask(UdpTestServer srv, JsonElement last, object? answer = null, bool giveUp = false) =>
        Read(srv.Http.PostAsJsonAsync("/api/join/wait", new { ticket = last.GetProperty("ticket").GetString(), seen = last.GetProperty("version").GetInt32(), cardId = last.GetProperty("cardId").GetInt32(), answer, giveUp }));

    private const string Manifest = "game 'gta5'\nserver_script 's.lua'\n";

    [Fact]
    public async Task NobodyListening_OrSayingYesAtOnce_ChangesNothing()
    {
        await using UdpTestServer srv = Open(("hello/fxmanifest.lua", Manifest),
            ("hello/s.lua", "AddEventHandler('playerConnecting', function(name, reason, d) print('knock', name, source >= 65536, GetPlayerName(source), GetPlayerIdentifierByType(source, 'license'), #GetPlayers()) end) AddEventHandler('playerJoining', function(old) print('in', source, tonumber(old) >= 65536) end)"));
        (HttpStatusCode status, JsonElement body) = await Join(srv, "a1");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(body.GetProperty("ok").GetBoolean());
        await Say("knock\tAna\ttrue\tAna\tlicense:a1\t0");
        await srv.EnterAsync("b1", "Bea");
        await Say("in\t1\ttrue");
    }

    /// <summary>ESX has one character for each person: whoever comes back after their game closed has to leave first.</summary>
    [Fact]
    public async Task WhoComesBackAfterACrash_LeavesBeforeTheResourcesAreAsked()
    {
        await using UdpTestServer srv = Open(("one/fxmanifest.lua", Manifest), ("one/s.lua", """
            AddEventHandler('playerDropped', function(why) print('gone', source, why) end)
            AddEventHandler('playerConnecting', function(name) print('knock', #GetPlayers()) end)
            """));
        await srv.EnterAsync("a1", "Ana");
        await Say("knock\t0");
        Assert.Equal(HttpStatusCode.OK, (await Join(srv, "a1")).Status);
        await Say("knock\t1");  // the first game still speaks, and nobody puts it out
        (await srv.EnterAsync("b1", "Bea")).Dispose();  // it closes by itself, without a goodbye
        await Task.Delay(2300);
        lock (_log) _log.Clear();
        Assert.Equal(HttpStatusCode.OK, (await Join(srv, "b1")).Status);
        await Say("gone\t2\t");
        lock (_log) Assert.True(_log.FindIndex(l => l.Contains("gone\t2")) < _log.FindIndex(l => l.Contains("knock\t")));
    }

    [Fact]
    public async Task Refused_ByTheEvent_ByDone_AndWithoutWaiting()
    {
        await using UdpTestServer srv = Open(("gate/fxmanifest.lua", Manifest), ("gate/s.lua", """
            AddEventHandler('playerConnecting', function(name, setKickReason, deferrals)
                local id = GetPlayerIdentifierByType(source, 'license')
                if id == 'license:cancel' then setKickReason('Not today') CancelEvent() end
                if id == 'license:done' then deferrals.defer() Wait(0) deferrals.done('Not on the list') end
                if id == 'license:drop' then local s = source deferrals.defer() Wait(0) DropPlayer(s, 'Dropped') end
                if id == 'license:slow' then deferrals.defer() deferrals.update('Looking for you...') end
            end)
            """));
        foreach ((string id, string why) in new[] { ("cancel", "Not today"), ("done", "Not on the list"), ("drop", "Dropped") })
        {
            (HttpStatusCode status, JsonElement body) = await Join(srv, id);
            Assert.Equal((HttpStatusCode.Forbidden, "refused_by_resource", why), (status, body.GetProperty("code").GetString(), body.GetProperty("message").GetString()));
        }
        Assert.Equal(0, srv.Host.Players.GetAll().Count(p => p.PlayerId is "cancel" or "done" or "drop"));  // nothing of them stays
        (HttpStatusCode old, JsonElement said) = await Join(srv, "slow", canWait: false);
        Assert.Equal((HttpStatusCode.Forbidden, "launcher_update_required"), (old, said.GetProperty("code").GetString()));
        Assert.StartsWith("Looking for you...", said.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Waits_WithTextsAndAForm_AndComesInWhenAllAreDone()
    {
        await using UdpTestServer srv = Open(
            ("queue/fxmanifest.lua", Manifest), ("queue/s.lua", """
                AddEventHandler('playerConnecting', function(name, _, deferrals)
                    deferrals.defer()
                    for i = 3, 1, -1 do deferrals.update('Position ' .. i) Wait(700) end
                    deferrals.handover({ character = 'one', name = 'from the queue' })
                    deferrals.done()
                end)
                """),
            ("form/fxmanifest.lua", Manifest), ("form/s.lua", """
                AddEventHandler('playerConnecting', function(name, _, deferrals)
                    deferrals.defer()
                    Wait(2500)
                    local tries = 0
                    deferrals.presentCard({ type = 'AdaptiveCard', body = { { type = 'Input.Text', id = 'code' } } }, function(data, raw)
                        tries = tries + 1
                        print('answer', data.code, raw, source >= 65536)
                        Wait(50)
                        if data.code == '1234' then deferrals.done() elseif tries > 1 then deferrals.done('Wrong twice') end
                    end)
                end)
                """),
            ("load/fxmanifest.lua", "loadscreen 'l.html'\n"), ("load/l.html", "x"));
        (HttpStatusCode status, JsonElement body) = await Join(srv, "p");
        Assert.Equal((HttpStatusCode.Accepted, "waiting"), (status, body.GetProperty("code").GetString()));
        var seen = new List<string> { body.GetProperty("message").GetString()! };
        while (status == HttpStatusCode.Accepted && body.GetProperty("cardId").GetInt32() == 0)
        {
            (status, body) = await Ask(srv, body);
            if (seen[^1] != body.GetProperty("message").GetString()) seen.Add(body.GetProperty("message").GetString()!);
        }
        Assert.Contains("Position 2", seen);
        Assert.Equal("code", JsonDocument.Parse(body.GetProperty("card").GetString()!).RootElement.GetProperty("body")[0].GetProperty("id").GetString());
        Assert.DoesNotContain(srv.Host.Players.GetAll(), p => p.PlayerId == "p");

        JsonElement ticket = body;
        (status, body) = await Ask(srv, ticket, new { code = "0000" });
        Assert.Equal(HttpStatusCode.Accepted, status);
        await Say("answer\t0000\t{\"code\":\"0000\"}\ttrue");
        for (int i = 0; i < 5 && status == HttpStatusCode.Accepted; i++) (status, body) = await Ask(srv, body, new { code = "1234" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotEmpty(body.GetProperty("sessionToken").GetString()!);
        (status, _) = await Ask(srv, ticket);
        Assert.Equal(HttpStatusCode.Gone, status);  // a ticket works once

        string facts = srv.Host.ScriptWorld!.LoadScreenFor("p", "Ana")!.Facts;
        JsonElement handover = JsonDocument.Parse(facts).RootElement.GetProperty("handover");
        Assert.Equal(("one", "from the queue"), (handover.GetProperty("character").GetString(), handover.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task TheDemonstration_AsksOnlyWhenTheOwnerSaysSo()
    {
        await using UdpTestServer srv = Open(ScriptWorldTests.Shipped());
        ConsoleCommandProcessor.TryExecute("/resource start scarlett-demo", srv.Host, srv.Config);
        await Say("[script:scarlett-demo] started");
        Assert.Equal(HttpStatusCode.OK, (await Join(srv, "a")).Status);
        ConsoleCommandProcessor.TryExecute("/demo puerta", srv.Host, srv.Config);
        await Say("La puerta pregunta a quien entra");
        (HttpStatusCode status, JsonElement body) = await Join(srv, "b");
        Assert.Contains("puesto 3 de la cola", body.GetProperty("message").GetString());
        for (int i = 0; i < 20 && status == HttpStatusCode.Accepted && body.GetProperty("cardId").GetInt32() == 0; i++) (status, body) = await Ask(srv, body);
        for (int i = 0; i < 5 && status == HttpStatusCode.Accepted; i++) (status, body) = await Ask(srv, body, new { who = "Lucia", born = "1999-01-02" });
        Assert.Equal(HttpStatusCode.OK, status);
        await Say("Ana entra como Lucia, nacido el 1999-01-02");
    }

    [Fact]
    public async Task ResourceThatStops_OrThatNeverDecides_DoesNotLetAnybodyIn()
    {
        await using UdpTestServer srv = Open(("stuck/fxmanifest.lua", Manifest), ("stuck/s.lua", "AddEventHandler('playerConnecting', function(_, _, d) d.defer() end)"),
            ("js/fxmanifest.lua", "server_script 's.js'\n"), ("js/s.js", """
                on('playerConnecting', (name, reason, deferrals) => {
                    deferrals.defer();
                    deferrals.presentCard({ body: [] }, (data, raw) => { console.log(`js ${data.x} ${raw} ${source}`); deferrals.done(); });
                });
                """));
        (_, JsonElement first) = await Join(srv, "p");
        Assert.NotEqual(0, first.GetProperty("cardId").GetInt32());
        (HttpStatusCode status, JsonElement body) = await Ask(srv, first, new { x = 7 });
        await Say("js 7 {\"x\":7} 65536");
        srv.Host.SetResourceRunning("stuck", false);
        for (int i = 0; i < 5 && status == HttpStatusCode.Accepted; i++) (status, body) = await Ask(srv, body);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("'stuck' stopped", body.GetProperty("message").GetString());
        // Somebody with the ticket of another player gets nothing.
        (status, _) = await Read(srv.Http.PostAsJsonAsync("/api/join/wait", new { ticket = "00", seen = 0 }));
        Assert.Equal(HttpStatusCode.Gone, status);
    }

    [Fact]
    public async Task Rules_KnowAPlayerByEachOfItsNames_AndResourcesMayWriteThemWithPermission()
    {
        await using UdpTestServer srv = Open(
            ("jobs/fxmanifest.lua", Manifest), ("jobs/s.lua", """
                RegisterCommand('boss', function(source, args, raw) print('boss', source, raw) end, true)
                RegisterCommand('check', function(source) print('may', IsPlayerAceAllowed(source, 'command.boss'), IsPlayerAceAllowed(source, 'shop.open')) end)
                RegisterCommand('hire', function(source) ExecuteCommand(('add_principal identifier.%s group.staff'):format(GetPlayerIdentifierByType(source, 'license'))) end)
                AddEventHandler('playerDropped', function(reason) print('left', source, GetPlayerName(source), GetPlayerIdentifier(source, 0), reason) end)
                """));
        srv.Host.TryRunScriptCommand("add_ace group.staff command allow");
        srv.Host.TryRunScriptCommand("add_ace builtin.everyone shop allow");
        ScriptClient c = await ScriptClient.EnterAsync(srv, "worker", "Wo");
        Task Type(string line) { c.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: line)); return c.Pump(); }
        await Type("check");
        await Say("may\tfalse\ttrue");
        await Type("boss one");
        await Say("Wo is not allowed to use /boss");
        await c.Until(() => c.Got.Any(m => m.Name == "chat:addMessage" && System.Text.Encoding.UTF8.GetString(m.Data).Contains("/boss")), "whoever may not is not told");
        await Type("hire");
        await Say("needs: add_ace resource.jobs command.add_principal allow");
        srv.Host.TryRunScriptCommand("add_ace resource.jobs command.add_principal allow");
        await Type("hire");
        await Type("boss two");
        await Say("boss\t1\tboss two");
        srv.Host.TryRunScriptCommand("add_ace identifier.license:worker command.boss deny");
        await Type("check");
        await Say("may\tfalse\ttrue");
        srv.Host.KickPlayer("worker", "Too much noise");
        await Say("left\t1\tWo\tlicense:worker\tToo much noise");
    }

    /// <summary>It is put out while its first words are being read: it does not stay inside without a session, where nobody would ever say that it left.</summary>
    [Fact]
    public async Task WhoeverIsPutOutAsItComesIn_IsNotLeftInside()
    {
        await using UdpTestServer srv = Open(("book/fxmanifest.lua", Manifest), ("book/s.lua", """
            AddEventHandler('playerJoining', function() print('in', GetPlayerName(source), #GetPlayers()) end)
            AddEventHandler('playerDropped', function() print('out', GetPlayerName(source)) end)
            """));
        bool putOut = false;
        srv.Relay.Line += line =>
        {
            if (putOut || !line.Contains("early")) return;
            putOut = true;
            srv.Host.KickPlayer("early", "Not today");
        };
        Snet2UdpClient c = srv.Client("early", await srv.JoinAsync("early", "Soon"));
        await c.ConnectAsync(TimeSpan.FromSeconds(3));
        await UdpTestServer.WaitUntil(() => putOut);
        await ScriptClient.EnterAsync(srv, "later", "Wo");
        await Say("in\tWo\t1");
        Assert.False(Said("Soon\t"), string.Join('\n', _log));
    }

    [Theory]
    [InlineData("command.kick", true)]
    [InlineData("command", true)]
    [InlineData("commander", false)]
    [InlineData("command.quit", false)]
    [InlineData("other", false)]
    public void Ace_CoversWhatHangsFromIt_AndTheClosestRuleWins(string ace, bool expected)
    {
        var rules = new AcePermissionService(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"));
        rules.AddAce("group.x", "command", true, persist: false);
        rules.AddAce("group.x", "command.quit", false, persist: false);
        rules.AddPrincipal("identifier.license:1", "group.x", persist: false);
        Assert.Equal(expected, rules.IsAllowed(["player.3", "identifier.license:1"], ace));
        Assert.False(rules.IsAllowed(["player.3", "identifier.license:2"], ace));
    }
}
