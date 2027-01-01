using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Import;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class ServerImportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"ss-import-{Guid.NewGuid():N}");
    public void Dispose() { I18n.Apply("es"); if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    private void Put(string path, string text)
    {
        string full = Path.Combine(_root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }
    private static ImportNote? Note(ImportedResource r, string key, string? arg = null) => r.Notes.FirstOrDefault(n => n.Key == "str.import." + key && (arg is null || n.Args[0] == arg));

    private Dictionary<string, ImportedResource> Read(out ImportAnalysis all) { all = ServerImport.Analyze(_root); return all.Resources.ToDictionary(r => r.Id); }

    [Fact]
    public void AServerOfFiveM_IsReadWithoutRunningAnything()
    {
        Put("server.cfg", """
            sv_licenseKey "cfxk_secret_key"
            set mysql_connection_string "mysql://root:secret_password@localhost/fivem"
            set steam_webApiKey "secret_steam"
            exec other.cfg
            exec missing.cfg
            ensure [core]
            ensure good
            ensure lost
            ensure monitor
            stop off
            add_ace group.admin command allow
            """);
        Put("other.cfg", "ensure off\nensure node\n");
        // It would never end if somebody ran it.
        Put("resources/[core]/good/fxmanifest.lua", "while true do end\nfx_version 'cerulean'\ngame 'gta5'\nserver_scripts { '@oxmysql/lib/MySQL.lua', 'server/*.lua' }\nclient_script 'client.lua'\ndependencies { '/server:5848', 'oxmysql' }");
        Put("resources/[core]/good/server/main.lua", "while true do end RegisterNetEvent('a', function() TriggerClientEvent('b', source) end)");
        Put("resources/[core]/good/client.lua", "-- SetVehicleTuningPart(1)\nlocal t = [[ NoFunction() ]] print('Another(')\nfunction Mine() end\nlocal function Own() end\nMine() Own() if Maybe then Maybe() end CreateThread(function() Wait(0) end)");
        Put("resources/[core]/good/good.sql", "CREATE TABLE a (id INT)");
        Put("resources/[core]/framework/fxmanifest.lua", "client_script 'c.lua'\nshared_script 's.lua'");
        Put("resources/[core]/framework/c.lua", "NoSuchThing(1) SetVehicleTuningPart(2) SetPedHairColor(1) SetPedComponentVariation(1) CreateVehicle(`adder`, 1, 2, 3)");
        Put("resources/[core]/framework/s.lua", "if IsDuplicityVersion() then GetPlayerPing(1) else DrawRect(1) end");
        Put("resources/off/fxmanifest.lua", "server_script 'gone.lua'");
        Put("resources/node/fxmanifest.lua", "server_script 'index.js'");
        Put("resources/node/index.js", "const fs = require('fs'); const x = require('./own'); import y from 'node:path';");
        Put("resources/web/fxmanifest.lua", "client_script 'c.js'\nserver_script 's.js'");
        Put("resources/web/c.js", "// NoOne(1)\nconst Mine = (a) => a, { Other } = {}; class Box {}\nconst re = /[/\"]Nobody(/, s = `Nobody(${1})`, half = 4 / 2;\nnew Box(); Mine(1); Other(); x.Method(); T(1); Number('3'); setTick(() => { DrawRect(0, 0, 1, 1); });\nif (typeof MaybeThis === 'function') MaybeThis();\nSetVehicleTuningPart(1); NoSuchThing(2);");
        Put("resources/web/s.js", "GetPlayerPing(source); emitNet('a', -1);");
        Put("resources/friend/fxmanifest.lua", "dependency 'node'\nserver_script 'a.lua'");
        Put("resources/friend/a.lua", "print(1)");
        Put("resources/locked/fxmanifest.lua", "server_script 'a.lua'");
        Put("resources/locked/.fxap", "x");
        Put("resources/sharp/fxmanifest.lua", "client_script 'a.net.dll'\ndependency 'nobody'");
        Put("resources/cars/fxmanifest.lua", "files { 'data/*.meta' }\ndata_file 'HANDLING_FILE' 'data/handling.meta'");
        Put("resources/cars/stream/car.yft", "x");
        Put("resources/pages/readme.txt", "x");

        Dictionary<string, ImportedResource> r = Read(out ImportAnalysis all);
        Assert.Equal(ImportVerdict.Works, r["good"].Verdict);
        Assert.Equal(["good.sql"], r["good"].SqlFiles);
        Assert.NotNull(Note(r["good"], "functionAsked", "Maybe"));
        Assert.Single(r["good"].Notes);
        Assert.Equal((ImportVerdict.Partly, true), (r["framework"].Verdict, r["framework"].Started));
        Assert.Equal("", Note(r["framework"], "function", "NoSuchThing")!.Args[1]);
        Assert.NotEqual("", Note(r["framework"], "function", "SetVehicleTuningPart")!.Args[1]);
        Assert.NotEqual("", Note(r["framework"], "functionIdle", "SetPedHairColor")!.Args[1]);
        foreach (string kind in new[] { "function", "functionIdle" }) Assert.Null(Note(r["framework"], kind, "SetPedComponentVariation"));
        Assert.NotNull(Note(r["framework"], "models"));
        Assert.Null(Note(r["framework"], "function", "GetPlayerPing"));
        Assert.Equal((ImportVerdict.Partly, false), (r["off"].Verdict, r["off"].Started));
        Assert.Equal("fs, path", Note(r["node"], "node")!.Args[0]);
        Assert.Equal(ImportVerdict.Partly, r["web"].Verdict);
        Assert.Equal(["MaybeThis", "NoSuchThing", "SetVehicleTuningPart"], r["web"].Notes.Select(n => n.Args[0]).Order());
        Assert.NotNull(Note(r["web"], "functionAsked", "MaybeThis"));
        Assert.Equal(ImportVerdict.No, r["friend"].Verdict);
        Assert.NotNull(Note(r["friend"], "needsBroken", "node"));
        Assert.NotNull(Note(r["locked"], "locked"));
        Assert.True(Note(r["sharp"], "csharp") is not null && Note(r["sharp"], "needs", "nobody") is not null);
        Assert.Equal(ImportVerdict.No, r["cars"].Verdict);
        Assert.Equal(["lost"], all.Absent);
        Assert.Equal(["aces", "convars", "exec", "mysql", "noManifest"], all.Server.Select(n => n.Key["str.import.".Length..]).Order());

        foreach (string language in new[] { "en", "es", "pt" })
        {
            I18n.Apply(language);
            string report = ImportReport.Write(all);
            Assert.DoesNotContain("secret", report);
            Assert.DoesNotContain("str.import", report);
            Assert.Contains("`SetVehicleTuningPart`", report);
        }
    }

    [Fact]
    public void NamesOfOthers_DoNotBreakTheReport_AndAFolderOutsideIsNotRead()
    {
        Put("resources/odd/fxmanifest.lua", "server_scripts { '../../secret.lua', 'a|b`[x](http://y).lua' }\ndependency '[click](http://bad) | x'");
        Put("secret.lua", "NoSuchThing()");
        ImportedResource odd = Read(out ImportAnalysis all)["odd"];
        Assert.Null(Note(odd, "function"));
        string row = ImportReport.Write(all).Split('\n').Single(l => l.StartsWith("| `odd`", StringComparison.Ordinal));
        Assert.Equal(5, row.Count(c => c == '|'));
        Assert.Throws<DirectoryNotFoundException>(() => ServerImport.Analyze(Path.Combine(_root, "none")));
    }

    [Fact]
    public async Task TheConsole_LeavesTheReportBesideTheServer()
    {
        Put("resources/a/fxmanifest.lua", "server_script 'a.lua'");
        Put("resources/a/a.lua", "print(1)");
        await using var srv = new UdpTestServer();
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        srv.Host.Log += log.Enqueue;
        I18n.Apply("en");
        ConsoleCommandProcessor.TryExecute($"/import \"{_root}\"", srv.Host, srv.Config);
        await UdpTestServer.WaitUntil(() => log.Any(l => l.Contains("Report saved in")), 10000);
        string file = log.Single(l => l.Contains("Report saved in"))[^1..] == "d" ? log.Last(l => l.Contains(".md")).Split(" in ")[1] : "";
        Assert.StartsWith("# What would work", (await File.ReadAllTextAsync(file)).TrimStart('\uFEFF'));
        Assert.False(srv.Host.Resources.IsRunning("a"));
    }
}
