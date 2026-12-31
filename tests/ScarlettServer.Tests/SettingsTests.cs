using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>/set and /setr in the console of the server. The notes of the phone tell people to write them there.</summary>
public sealed class SettingsTests
{
    [Fact]
    public async Task TheConsole_ChangesWhatTheResourcesRead()
    {
        var log = new List<string>();
        await using var srv = new UdpTestServer(c => c.BaseResources = "", host =>
        {
            host.Log += line => { lock (log) log.Add(line); };
            string dir = Path.Combine(host.Resources.DirectoryPath, "reads");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
            File.WriteAllText(Path.Combine(dir, "s.lua"), "RegisterCommand('tell', function(_, a) print('TOLD', GetConvar(a[1], 'nothing')) end)");
        });
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        void Do(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config), line);
        async Task Hears(string text) => await UdpTestServer.WaitUntil(() => { lock (log) return log.Any(l => l.Contains(text)); });
        string? Known(string name) => a.Of(ScriptMessageKind.Convar).LastOrDefault(m => m.Name == name)?.Text;

        Do("/setr scarlett_phone off");
        await a.Until(() => Known("scarlett_phone") == "off", "the player does not know it");
        Do("/set scarlett_phone icons");  // it goes on being shared, as in FiveM
        await a.Until(() => Known("scarlett_phone") == "icons", "the player does not know the new one");
        Do("/set shop_name \"Two words\"");
        Do("/tell shop_name");
        await Hears("TOLD\tTwo words");
        Assert.Null(Known("shop_name"));
        Do("/set shop_name");
        await Hears("shop_name -> \"Two words\"");

        // The number that the commands of ESX and QBCore ask for.
        Do("/players");
        await Hears($"  {a.Number}  Ana  (a)  at 0.0, 0.0, 0.0");

        // What is private is not written in the log, and the address of the database never goes to the players.
        Do("/set shop_api_key abcd1234");
        Do("/setr mysql_connection_string mysql://u:p4ss@h/db");
        await Hears("shop_api_key -> (hidden)");
        await Hears("has a password inside");
        await a.Quiet(200);
        Assert.Null(Known("mysql_connection_string"));
        lock (log) Assert.DoesNotContain(log, l => l.Contains("abcd1234") && !l.Contains("/set") || l.Contains("p4ss") && !l.Contains("/setr"));
    }
}
