using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The database as the resources see it, with the oxmysql that comes with the server and the names of VI-MP.</summary>
public sealed class OxmysqlTests
{
    private readonly List<string> _log = [];
    private string All() { lock (_log) return string.Join("\n", _log); }
    private bool Said(string text) => All().Contains(text);
    private async Task Say(string text) { for (int i = 0; i < 300 && !Said(text); i++) await Task.Delay(15); Assert.True(Said(text), $"'{text}' was not said:\n{All()}"); }

    private UdpTestServer Open(Action<ServerConfig> configure, params (string Path, string Content)[] files) => new(configure, prepare: host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        foreach ((string path, string content) in files)
        {
            string full = Path.Combine(host.Resources.DirectoryPath, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
    });

    private const string Uses = "game 'gta5'\nserver_scripts { '@oxmysql/lib/MySQL.lua', 's.lua' }\ndependency 'oxmysql'\n";

    [Fact]
    public async Task MySQL_WaitsAndCallsBack_WithTheShapesOfOxmysql()
    {
        await using UdpTestServer srv = Open(c => c.BaseResources = "", ("job/fxmanifest.lua", Uses), ("job/s.lua", """
            local function show(v) return type(v) == 'table' and json.encode(v) or tostring(v) end
            MySQL.ready(function()
                MySQL.query.await('CREATE TABLE IF NOT EXISTS users (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(40), cash INT DEFAULT 0, vip TINYINT(1) DEFAULT 0)')
                print('insert', MySQL.insert.await('INSERT INTO users (name, cash) VALUES (?, ?)', { 'Ana', 10 }), MySQL.insert.await('INSERT INTO users SET name = @name, vip = @vip', { ['@name'] = 'Bea', vip = true }))
                print('scalar', MySQL.scalar.await('SELECT cash FROM users WHERE name = ?', { 'Ana' }), MySQL.scalar.await('SELECT cash FROM users WHERE name = ?', { 'nobody' }))
                local one = MySQL.single.await('SELECT * FROM users WHERE id = ?', { 2 })
                print('single', one.name, one.vip, MySQL.single.await('SELECT * FROM users WHERE id = 99'))
                print('query', #MySQL.query.await('SELECT * FROM users'), #MySQL.query.await('SELECT * FROM users WHERE id > 50'))
                print('update', MySQL.update.await('UPDATE users SET cash = cash + ? WHERE id < 10', { 5 }))
                print('prepare', MySQL.prepare.await('SELECT cash FROM users WHERE id = ?', { 1 }), show(MySQL.prepare.await('SELECT cash FROM users WHERE id = ?', { { 1 }, { 2 } })))
                print('transaction', MySQL.transaction.await({ 'UPDATE users SET cash = 1', 'UPDATE nothing SET x = 1' }), MySQL.scalar.await('SELECT SUM(cash) FROM users'))
                print('kept', MySQL.transaction.await({ { query = 'UPDATE users SET cash = ? WHERE id = 1', values = { 100 } }, { 'UPDATE users SET cash = 200 WHERE id = ?', { 2 } } }), MySQL.scalar.await('SELECT SUM(cash) FROM users'))
                local ok, why = pcall(MySQL.query.await, 'SELECT * FROM missing')
                print('error', ok, tostring(why):find('missing') ~= nil)
                print('start', MySQL.startTransaction(function(query) query('UPDATE users SET cash = 0') return false end), MySQL.scalar.await('SELECT SUM(cash) FROM users'))
                print('started', MySQL.startTransaction(function(query) local r = query('SELECT cash FROM users WHERE id = ?', { 1 }) query('UPDATE users SET cash = ? WHERE id = 2', { r[1].cash }) end), MySQL.scalar.await('SELECT SUM(cash) FROM users'))
                MySQL.query('SELECT name FROM users ORDER BY id', {}, function(rows) print('called back', rows[1].name) end)
                MySQL.scalar('SELECT COUNT(*) FROM users', function(n) print('without values', n) end)
                MySQL.Async.fetchAll('SELECT * FROM users WHERE name = @n', { ['@n'] = 'Bea' }, function(rows) print('old async', rows[1].cash) end)
                print('old sync', MySQL.Sync.fetchScalar('SELECT name FROM users WHERE id = 1'), MySQL.Sync.execute('DELETE FROM users WHERE id = 1'))
                MySQL.update('UPDATE missing SET x = 1', {}, function() print('never') end)
                print('store', MySQL.Sync.store('SELECT 1'))
            end)
            """));
        foreach (string line in new[]
        {
            "insert\t1\t2", "scalar\t10\tnil", "single\tBea\ttrue\tnil", "query\t2\t0", "update\t2", "prepare\t15\t[15,5]", "transaction\tfalse\t20", "kept\ttrue\t300", "error\tfalse\ttrue",
            "start\tfalse\t300", "started\ttrue\t200", "called back\tAna", "without values\t2", "old async\t100", "old sync\tAna\t1", "store\tSELECT 1", "MySQL.update",
        }) await Say(line);
        Assert.False(Said("never"));
        Assert.True(File.Exists(srv.Host.Database.FilePath));
    }

    [Fact]
    public async Task Exports_FromLuaAndJavaScript_UnderTheThreeNames()
    {
        await using UdpTestServer srv = Open(c => c.BaseResources = "",
            ("a/fxmanifest.lua", "game 'gta5'\nserver_script 's.lua'\ndependencies { 'mysql-async', 'oxmysql' }\n"),
            ("a/s.lua", """
                CreateThread(function()
                    exports.oxmysql:query_async('CREATE TABLE t (id INT AUTO_INCREMENT PRIMARY KEY, v TEXT)')
                    print('id', exports['mysql-async']:insertSync('INSERT INTO t (v) VALUES (?)', { 'x' }))
                    exports.oxmysql:scalar('SELECT v FROM t WHERE id = ?', { 1 }, function(v) print('v', v) end)
                    exports.ghmattimysql:execute('SELECT * FROM t', {}, function(r) print('rows', #r) ExecuteCommand('ensure b') end)
                    print('state', GetResourceState('oxmysql'), GetResourceState('mysql-async'))
                    local rows, cols = VimpDbQuery('SELECT id, v FROM t; SELECT v AS w, id FROM t')
                    print('vimp', rows[1].w, cols[1], cols[2], VimpDbQuery('UPDATE t SET v = ?', { 'y' }).affectedRows, pcall(VimpDbQuery, 'nonsense'))
                    print('vimp transaction', VimpDbTransaction({ 'UPDATE t SET v = 1', { query = 'INSERT INTO t (v) VALUES (?)', values = { 'z' } } }), (VimpDbTransaction({ 'DELETE FROM t', 'nonsense' })))
                    TriggerEvent('go')
                end)
                """),
            ("b/fxmanifest.lua", "game 'gta5'\nserver_script 's.js'\n"),
            ("b/s.js", """
                on('go', async () => {
                    const rows = await exports.oxmysql.query_async('SELECT * FROM t ORDER BY id', []);
                    console.log('js rows', rows.length, rows[1].v);
                    exports.oxmysql.scalar('SELECT COUNT(*) FROM t WHERE v = ?', ['z'], (n) => console.log('js count', n));
                    console.log('js insert', await exports.oxmysql.insert('INSERT INTO t (v) VALUES (?)', ['js']));
                    try { await exports.oxmysql.query('nonsense'); } catch (e) { console.log('js error', e.message.includes('nonsense')); }
                });
                """));
        foreach (string line in new[] { "id\t1", "v\tx", "rows\t1", "state\tstarted\tstarted", "vimp\tx\tw\tid\t1\tfalse", "vimp transaction\ttrue\tfalse", "js rows 2 z", "js count 1", "js insert 3", "js error true" }) await Say(line);
    }

    [Fact]
    public async Task TheDatabaseOfTheOwner_AndTheOneThatNeedsNode()
    {
        const string Client = "game 'gta5'\nserver_scripts { '@oxmysql/lib/MySQL.lua', 's.lua' }\n";
        await using (UdpTestServer srv = Open(c => c.BaseResources = "",
            ("[db]/oxmysql/fxmanifest.lua", "game 'gta5'\nserver_script 'dist/build.js'\n"), ("[db]/oxmysql/dist/build.js", "require('worker_threads')"), ("[db]/oxmysql/lib/MySQL.lua", "error('the one of Node')"),
            ("x/fxmanifest.lua", Client), ("x/s.lua", "MySQL.ready(function() print('ours', MySQL.scalar.await('SELECT 1')) end)")))
        {
            await Say("ours\t1");
            Assert.True(Said("needs Node.js"));
            Assert.True(srv.Host.Resources.IsBase("oxmysql"));
        }
        lock (_log) _log.Clear();
        await using (UdpTestServer srv = Open(c => c.BaseResources = "",
            ("oxmysql/fxmanifest.lua", "game 'gta5'\nserver_script 'own.lua'\n"), ("oxmysql/own.lua", "print('the one of the owner')"), ("oxmysql/lib/MySQL.lua", "MySQL = 'theirs'"),
            ("x/fxmanifest.lua", Client), ("x/s.lua", "print(MySQL)")))
        {
            await Say("the one of the owner");
            await Say("theirs");
            Assert.False(srv.Host.Resources.IsBase("oxmysql"));
        }
    }

    [Fact]
    public async Task TurnedOffWithItsOrders_AndSettingsThatAreKept()
    {
        await using UdpTestServer srv = Open(c => c.BaseResources = "", ("x/fxmanifest.lua", Uses.Replace("dependency 'oxmysql'\n", "")),
            ("x/s.lua", "RegisterCommand('ask', function() CreateThread(function() print('answer', pcall(MySQL.scalar.await, 'SELECT 7')) end) end)"));
        void Do(string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config) || srv.Host.TryRunScriptCommand(line));
        await Say("[script:x] started");
        Do("ask");
        await Say("answer\ttrue\t7");
        Do("/db off");
        Do("ask");
        await Say("the database is off");
        Do("/db on");
        lock (_log) _log.Clear();
        Do("ask");
        await Say("answer\ttrue\t7");
        Do("/db");
        await Say("SQLite, resources.db");
        Assert.True(srv.Host.Resources.IsRunning("oxmysql"));
        Do("/base oxmysql off");
        Assert.Null(srv.Host.Resources.Find("oxmysql"));
        Assert.Equal("-oxmysql", srv.Config.BaseResources);
        Do("/base oxmysql on");
        Assert.True(srv.Host.Resources.IsRunning("oxmysql"));
        Assert.Equal("", srv.Config.BaseResources);
        File.WriteAllText(Path.Combine(srv.Host.BaseDirectory, "install.sql"), "CREATE TABLE a (x INT); INSERT INTO a VALUES (1), (2);");
        Do("/db import install.sql");
        await Say("install.sql: imported");
        Do("/db import ../outside.sql");
        await Say("There is no '../outside.sql'");
    }

    [Theory]
    [InlineData("mysql://user:p%40ss@db.example:3307/game?charset=utf8mb4", "db.example", 3307, "user", "p@ss", "game", false)]
    [InlineData("mysql://root@localhost/es_extended", "localhost", 3306, "root", "", "es_extended", false)]
    [InlineData("mysql://a:b:c@d@10.0.0.1/x?ssl=true", "10.0.0.1", 3306, "a", "b:c@d", "x", true)]
    [InlineData("server=127.0.0.1;uid=me;password=a=b;database=fivem;port=3310", "127.0.0.1", 3310, "me", "a=b", "fivem", false)]
    [InlineData("user=root;host=h;database=q;charset=utf8mb4", "h", 3306, "root", "", "q", false)]
    public void ConnectionStrings_AsTheOnesOfFiveM(string text, string host, int port, string user, string password, string database, bool tls)
    {
        var a = Services.Database.MySqlAddress.Parse(text);
        Assert.Equal((host, port, user, password, database, tls), (a.Host, a.Port, a.User, a.Password, a.Database, a.Tls));
        if (password.Length > 0) Assert.DoesNotContain(password, a.ToString());
    }

    [Fact]
    public async Task TheDemonstration_CountsItsRows()
    {
        await using UdpTestServer srv = Open(c => c.BaseResources = "", ScriptWorldTests.Shipped());
        ConsoleCommandProcessor.TryExecute("/resource start scarlett-demo", srv.Host, srv.Config);
        ScriptClient a = await ScriptClient.EnterAsync(srv, "pa", "Ana");
        await a.Until(() => a.Of(ScriptMessageKind.ResourceStart).Any(m => m.Name == "scarlett-demo"), "it was not announced");
        for (int n = 1; n <= 2; n++)
        {
            a.Emit("demo:order", new MpWriter().Array(1).Text("datos"));
            string says = $"Fila {n} guardada en la base de datos. Tuyas hay {n}";
            await a.Until(() => a.Of(ScriptMessageKind.Event).Any(m => m.Name == "chat:addMessage" && System.Text.Encoding.UTF8.GetString(m.Data).Contains(says)), says);
        }
    }

    [Fact]
    public void BaseResources_AreWritten_AndWhatIsNotTheirsGoes()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"scarlett-base-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "old"));
            BaseResources.WriteTo(dir);
            Assert.False(Directory.Exists(Path.Combine(dir, "old")));
            Assert.Contains("oxmysql", BaseResources.Names);
            foreach (string name in BaseResources.Names) Assert.NotNull(ManifestParser.LoadFromFolder(Path.Combine(dir, name)));
        }
        finally { Directory.Delete(dir, recursive: true); }
        Assert.True(BaseResources.IsOn("", "chat"));
        Assert.False(BaseResources.IsOn("off", "chat"));
        Assert.Equal("-chat,-pvp", BaseResources.With("-pvp", "chat", false));
        Assert.True(BaseResources.IsOn(BaseResources.With("off", "oxmysql", true), "oxmysql"));
    }
}
