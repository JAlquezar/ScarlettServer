using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Database;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What the frameworks of FiveM expect from a server before they start: the order, the tables and the permissions.</summary>
public sealed class FrameworkTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"scarlett-fw-{Guid.NewGuid():N}");
    private readonly List<string> _log = [];
    private readonly List<ISqlSession> _open = [];
    public void Dispose()
    {
        foreach (ISqlSession s in _open) s.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static void Put(string root, string path, string content)
    {
        string full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private UdpTestServer Open(Action<ServerConfig>? configure, params (string Path, string Content)[] files) => new(configure, host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        foreach ((string path, string content) in files)
            if (path == "server.cfg") File.WriteAllText(Path.Combine(Path.GetDirectoryName(host.ConfigFilePath)!, path), content);
            else Put(host.Resources.DirectoryPath, path, content);
    });
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text, StringComparison.Ordinal)); }
    private async Task Say(string text) { for (int i = 0; i < 400 && !Said(text); i++) await Task.Delay(15); lock (_log) Assert.True(_log.Any(l => l.Contains(text, StringComparison.Ordinal)), $"'{text}' was not said:\n{string.Join("\n", _log)}"); }

    private static string Order(IEnumerable<ParsedResourceManifest> all, Func<ParsedResourceManifest, IEnumerable<string>>? uses = null, Func<string, int>? turn = null) =>
        string.Join(" ", ResourceGraphResolver.ResolveStartOrder(all, uses, turn).StartOrder.Select(m => m.Id));

    [Fact]
    public void Order_FollowsWhatEachOneUses_AndThoseThatUseEachOtherStartAnyway()
    {
        ParsedResourceManifest M(string id, params string[] needs) => new() { Id = id, Dependencies = [.. needs] };
        ParsedResourceManifest[] all = [M("bank"), M("core"), M("jobs", "bank"), M("zeta")];
        Assert.Equal("bank core jobs zeta", Order(all));
        Assert.Equal("core bank jobs zeta", Order(all, m => m.Id is "bank" or "jobs" ? ["core", "it-is-not-here"] : []));
        Assert.Equal("zeta bank core jobs", Order(all, turn: id => id == "zeta" ? 0 : 1));
        // bank and core use each other: nobody is left out, and what is declared still wins.
        DependencyResolutionResult loop = ResourceGraphResolver.ResolveStartOrder(all, m => m.Id switch { "bank" => ["core", "jobs"], "core" => ["bank"], _ => [] });
        Assert.Empty(loop.CyclicResources);
        Assert.Equal("zeta core bank jobs", string.Join(" ", loop.StartOrder.Select(m => m.Id)));

        Put(_dir, "a/s.lua", "local Core = exports['core-x']:Get()\nMySQL = exports.oxmysql.x\n-- exports['comment']:No()\nlocal function f()\n    exports['later']:Get()\nend\nexports('own', f)\n");
        var a = new ParsedResourceManifest { Id = "a", ServerScripts = ["s.lua", "@lib/x.lua", "@a/s.lua", "gone.lua"] };
        Assert.Equal("core-x lib oxmysql", string.Join(" ", ResourceUses.Of(a, Path.Combine(_dir, "a")).Order()));
    }

    [Fact]
    public async Task Server_StartsTheFrameworkFirst_WithItsTablesAndItsPermissions()
    {
        const string manifest = "fx_version 'cerulean'\ngame 'gta5'\nserver_script 's.lua'\n";
        await using UdpTestServer srv = Open(c => c.BaseResources = "",
            ("aaa/fxmanifest.lua", manifest), ("aaa/s.lua", "local Core = exports['qb-core']:Get()\nprint('core has', Core.name)"),
            ("bbb/fxmanifest.lua", manifest), ("bbb/s.lua", "print('other order', ExecuteCommand('add_ace group.x command.y allow'))"),
            ("qb-core/fxmanifest.lua", "fx_version 'cerulean'\ngame 'gta5'\nserver_scripts { '@oxmysql/lib/MySQL.lua', 's.lua' }\n"),
            ("qb-core/qbcore.sql", "CREATE TABLE `bans` (`id` int(11) NOT NULL AUTO_INCREMENT, `name` varchar(50) DEFAULT NULL, PRIMARY KEY (`id`));\nINSERT INTO `bans` (`name`) VALUES ('nobody');"),
            ("qb-core/s.lua", """
                exports('Get', function() return { name = 'qb' } end)
                ExecuteCommand('add_ace qbcore.god command.special allow')
                print('rule', IsPrincipalAceAllowed('qbcore.god', 'command.special'), IsPrincipalAceAllowed('group.owner', 'command.special'))
                SetGameType('Roleplay') SetMapName('Leonida')
                print('says', GetConvar('gametype', '-'), GetConvar('mapname', '-'))
                print('file', LoadResourceFile(GetCurrentResourceName(), '/s.lua') ~= nil)
                CreateThread(function() print('bans', MySQL.scalar.await('SELECT name FROM bans')) end)
                """));
        await Say("core has\tqb");
        await Say("rule\ttrue\ttrue");
        await Say("says\tRoleplay\tLeonida");
        await Say("file\ttrue");
        await Say("bans\tnobody");
        await Say("[database] qb-core: qbcore.sql was imported (1 tables, 0 columns and 1 rows that were missing)");
        await Say("other order\tfalse");  // only the frameworks

        Assert.True(ConsoleCommandProcessor.TryExecute("/frameworks off", srv.Host, srv.Config));
        Assert.False(srv.Config.Frameworks);
        Assert.False(srv.Host.Ace.IsAllowed("resource.qb-core", "command.add_ace"));
        Assert.True(ConsoleCommandProcessor.TryExecute("/frameworks on", srv.Host, srv.Config));
        Assert.True(srv.Host.Ace.IsAllowed("resource.qb-core", "command.add_ace"));
        Assert.True(ConsoleCommandProcessor.TryExecute("/db tables off", srv.Host, srv.Config));
        Assert.False(srv.Config.DatabaseTables);

        // Two frameworks at once: the server says it.
        Put(srv.Host.Resources.DirectoryPath, "es_extended/fxmanifest.lua", manifest);
        Put(srv.Host.Resources.DirectoryPath, "es_extended/s.lua", "");
        srv.Host.Resources.ScanAndReload();
        srv.Host.SetResourceRunning("es_extended", true);
        await Say("es_extended and qb-core are running at once");
    }

    [Fact]
    public async Task ServerCfg_SaysNo_AndGivesTheOrder()
    {
        const string manifest = "fx_version 'cerulean'\ngame 'gta5'\nserver_script 's.lua'\n";
        await using UdpTestServer srv = Open(null,
            ("server.cfg", "add_ace resource.es_extended command.add_ace deny\nensure zeta\nensure alpha\n"),
            ("alpha/fxmanifest.lua", manifest), ("alpha/s.lua", "print('zeta is', GetResourceState('zeta'))"),
            ("zeta/fxmanifest.lua", manifest), ("zeta/s.lua", "print('alpha is', GetResourceState('alpha'))"),
            ("es_extended/fxmanifest.lua", manifest), ("es_extended/s.lua", "print('denied', ExecuteCommand('add_ace group.x command.y allow'), ExecuteCommand('add_principal a.b group.x'))"));
        await Say("zeta is\tstarted");
        await Say("alpha is\tstopped");
        await Say("denied\tfalse\ttrue");
    }

    [Fact]
    public void MissingTables_OnlyAdds_AndTheSecondTimeThereIsNothingToDo()
    {
        var s = new SqliteSession(Path.Combine(_dir, "t.db"));
        _open.Add(s);
        s.Run("CREATE TABLE jobs (name varchar(50) NOT NULL, label varchar(50), PRIMARY KEY (name)); INSERT INTO jobs VALUES ('police', 'Mine')", SqlParameters.None, several: true);
        MissingTables.Source F(string file, string sql) => new("r", file, sql);
        MissingTables.Source[] files =
        [
            // It adds a column to a table that is made later.
            F("identity.sql", "ALTER TABLE `users`\n ADD COLUMN `firstname` VARCHAR(16) NULL DEFAULT NULL,\n ADD COLUMN `height` INT NULL DEFAULT NULL AFTER `firstname`;"),
            F("core.sql", "CREATE DATABASE IF NOT EXISTS `x`; USE `x`;\nCREATE TABLE `users` (`identifier` VARCHAR(60) NOT NULL, PRIMARY KEY (`identifier`)) ENGINE=InnoDB;\nCREATE TABLE IF NOT EXISTS `jobs` (`name` VARCHAR(50) NOT NULL, `label` VARCHAR(50), `whitelisted` TINYINT(1) NOT NULL DEFAULT 0, PRIMARY KEY (`name`));\nINSERT INTO `jobs` (`name`, `label`) VALUES ('police', 'Theirs');\nINSERT INTO `jobs` (`name`, `label`) VALUES ('taxi', 'Taxi');\nDROP TABLE `jobs`;\nDELETE FROM `jobs`;\nUPDATE `jobs` SET label = 'x';"),
            // As the programs that save a database write it.
            F("dump.sql", "CREATE TABLE `cars` (`id` int(11) NOT NULL, `plate` varchar(8) NOT NULL);\nINSERT INTO `cars` (`id`, `plate`) VALUES (4, 'AAA');\nALTER TABLE `cars` ADD PRIMARY KEY (`id`), ADD UNIQUE KEY `plate` (`plate`);\nALTER TABLE `cars` MODIFY `id` int(11) NOT NULL AUTO_INCREMENT, AUTO_INCREMENT=5;"),
            F("rows.sql", "INSERT INTO `jobs` (`name`, `label`) VALUES ('miner', 'Miner');"),
            F("broken.sql", "CREATE TABLE `a` (`b` 'x"),
        ];
        IReadOnlyList<TablesMade> first = MissingTables.Make(s, files);
        string Row(TablesMade t) => $"{t.File} {t.Tables}/{t.Columns}/{t.Rows}/{t.Left}/{t.Problems.Count}";
        Assert.Equal(["identity.sql 0/2/0/0/0", "core.sql 1/1/1/0/0", "dump.sql 1/0/1/0/0", "rows.sql 0/0/0/1/0", "broken.sql 0/0/0/0/1"], first.Select(Row));
        object?[] job = s.Run("SELECT label, whitelisted, (SELECT COUNT(*) FROM jobs) FROM jobs WHERE name = 'police'", SqlParameters.None).Rows.Single();
        Assert.Equal(["Mine", "2"], [job[0]!.ToString(), job[2]!.ToString()]);
        s.Run("INSERT INTO users (identifier, firstname, height) VALUES ('a', 'Eva', 170); INSERT INTO cars (plate) VALUES ('BBB')", SqlParameters.None, several: true);
        Assert.Equal("5", s.Run("SELECT id FROM cars WHERE plate = 'BBB'", SqlParameters.None).Rows.Single()[0]!.ToString());

        Assert.Equal(["rows.sql 0/0/0/1/0", "broken.sql 0/0/0/0/1"], MissingTables.Make(s, files).Select(Row));
        Assert.Equal("2", s.Run("SELECT COUNT(*) FROM jobs", SqlParameters.None).Rows.Single()[0]!.ToString());

        // The same table in the file of the collection and in the one of a resource: the first one brings it with its rows.
        MissingTables.Source[] twice = [F("all.sql", "CREATE TABLE `grades` (`name` VARCHAR(9), `label` VARCHAR(9), `pay` INT); INSERT INTO `grades` VALUES ('a', 'A', 1), ('b', 'B', 2);"),
            F("core/grades.sql", "CREATE TABLE IF NOT EXISTS `grades` (`name` VARCHAR(9), `label` VARCHAR(9)); INSERT INTO `grades` VALUES ('a', 'A'); CREATE TABLE `other` (`x` INT);")];
        Assert.Equal(["all.sql 1/0/2/0/0", "core/grades.sql 1/0/0/0/0"], MissingTables.Make(s, twice).Select(Row));

        // What a collection keeps beside its resources, or in a folder of its own that is called sql, as ESX does. Not what is above it.
        foreach (string name in new[] { "res/top.sql", "res/col/beside.sql", "res/col/[SQL]/legacy.sql", "res/col/[SQL]/uninstall.sql", "res/col/[core]/one/own.sql", "res/col/docs/no.sql" }) Put(_dir, name, "SELECT 1");
        string res = Path.Combine(_dir, "res");
        Assert.Equal(["col/beside.sql", "col/[SQL]/legacy.sql"], MissingTables.Beside(res, [Path.Combine(res, "col", "[core]", "one"), Path.Combine(res, "alone")]).Select(f => f.Resource + "/" + f.File));

        // Its two folders, copied one beside the other to the one of all the resources. A file that is loose there is of nobody.
        foreach (string name in new[] { "flat/[SQL]/legacy.sql", "flat/[core]/one/own.sql", "flat/loose.sql" }) Put(_dir, name, "SELECT 1");
        Assert.Equal(["flat/[SQL]/legacy.sql"], MissingTables.Beside(Path.Combine(_dir, "flat"), [Path.Combine(_dir, "flat", "[core]", "one")]).Select(f => f.Resource + "/" + f.File));

        // The ones for another version, or that take something away, are for somebody that knows it.
        foreach (string name in new[] { "a.sql", "migrate.sql", "sql/b.sql", "uninstall.sql", "sql/x/update_2.sql" }) Put(_dir, "r/" + name, "SELECT 1");
        Assert.Equal(["a.sql", "sql/b.sql"], MissingTables.Of("r", Path.Combine(_dir, "r")).Select(f => f.File));
    }

    [Fact]
    public void Database_WhatIsAskedAlone_EndsBeforeTheRest()
    {
        using var db = new DatabaseService(Path.Combine(_dir, "q.db"), _ => null, (_, _) => { });
        var said = new List<string>();
        void Ask(string name, bool alone, int ms) => db.Submit(_ => { Thread.Sleep(ms); lock (said) said.Add(name); return null; }, (_, _) => { }, alone: alone);
        Ask("before", false, 30);
        Ask("tables", true, 60);
        Ask("after", false, 0);
        db.Now(_ => null);
        Assert.Equal(["before", "tables", "after"], said);
    }
}
