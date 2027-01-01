using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A library that others load, made of several files and resources, as ox_lib is.</summary>
public sealed class LibraryTests
{
    private readonly List<string> _log = [];
    private bool Said(string text) { lock (_log) return _log.Any(l => l.Contains(text, StringComparison.Ordinal)); }
    private async Task Say(string text) { for (int i = 0; i < 300 && !Said(text); i++) await Task.Delay(15); lock (_log) Assert.True(_log.Any(l => l.Contains(text, StringComparison.Ordinal)), $"'{text}' was not said:\n{string.Join("\n", _log)}"); }

    private UdpTestServer Open(params (string Path, string Content)[] files) => new(c => c.BaseResources = "", host =>
    {
        host.Log += line => { lock (_log) _log.Add(line); };
        foreach ((string path, string content) in files)
        {
            string full = Path.Combine(host.Resources.DirectoryPath, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
    });

    private const string Head = "fx_version 'cerulean'\ngame 'gta5'\n";

    [Fact]
    public async Task ALibrary_IsFoundByTheNameThatItProvides_AndListsItsFiles()
    {
        await using UdpTestServer srv = Open(
            ("long-name/fxmanifest.lua", Head + "provide 'short'\nversion '1.2.3'\nfile 'init.lua'\n"), ("long-name/lib.lua", "return function(name) local ok, what = pcall(require, name) return ok, what end"), ("user/own.lua", "return 'own'"), ("long-name/init.lua", "Loaded = (Loaded or 0) + 1 return 'module'"),
            ("user/fxmanifest.lua", Head + "dependency 'short'\nserver_script 's.lua'\n"), ("user/texts/es.json", "{}"), ("user/texts/en.json", "{}"), ("user/texts/more/x.json", "{}"),
            ("user/s.lua", """
                print('found', GetResourceState('short'), GetResourceMetadata('short', 'version', 0), load(LoadResourceFile('short', 'init.lua'))())
                print('module', require('@short/init'), require('@short.init'), Loaded, pcall(require, 'own'))
                print('library', load(LoadResourceFile('short', 'lib.lua'), '@@short/lib.lua')()('own'))
                local me, names = GetCurrentResourceName(), {}
                local folder = io.readdir(('%s/%s'):format(GetResourcePath(me), 'texts'))
                for name in folder:lines() do names[#names + 1] = name end
                folder:close()
                print('names', table.concat(names, ' '), io.readdir('@user/texts/more'):read(), io.readdir(GetResourcePath(me) .. '/gone'))
                print('closed', io.readdir('C:/Windows'), io.readdir(GetResourcePath(me) .. '/../..'), (io.readdir('@user/../..')))
                print('list', table.concat(ListResourceFiles(me, 'texts'), ' '), ListResourceFiles(me)[1], ListResourceFiles(me, '../..'), ListResourceFiles('nobody'))
                print('moved', RenameResourceFile(me, 'texts/es.json', 'old/es.json'), LoadResourceFile(me, 'old/es.json'), LoadResourceFile(me, 'texts/es.json'), RenameResourceFile(me, 'texts/en.json', 'old/es.json'))
                print('gone', DeleteResourceFile(me, 'old/es.json'), DeleteResourceFile(me, 'old/es.json'), DeleteResourceFile(me, 'fxmanifest.lua'), DeleteResourceFile(me, '../long-name/init.lua'), DeleteResourceFile('short', 'init.lua'))
                SetStateBagValue('global', 'packed', msgpack.pack({ a = 5 }), #msgpack.pack({ a = 5 }), true)
                SetStateBagValue('global', 'plain', 'text', true)
                print('bags', GlobalState.packed.a, GlobalState.plain)
                """));
        await Say("found\tstarted\t1.2.3\tmodule");
        await Say("module\tmodule\tmodule\t3\ttrue\town");
        await Say("library\tfalse\tmodule 'own' not found");
        await Say("names\ten.json es.json more\tx.json\tnil");
        await Say("closed\tnil");
        Assert.False(Said("closed\ttable"));
        await Say("list\ten.json es.json more/\tfxmanifest.lua\tnil\tnil");
        await Say("moved\ttrue\t{}\tnil\tfalse");
        await Say("gone\ttrue\tfalse\tfalse\tfalse\tfalse");
        await Say("DeleteResourceFile in another resource needs: add_ace resource.user files.short allow");
        await Say("bags\t5\ttext");
        Assert.True(File.Exists(Path.Combine(srv.Host.Resources.DirectoryPath, "long-name", "init.lua")));
    }

    [Fact]
    public async Task AnExport_MayBeOfferedByAnsweringTheEventOfFiveM_AlsoInTheNameOfAnother()
    {
        await using UdpTestServer srv = Open(
            ("lib/fxmanifest.lua", Head + "server_script 's.lua'\n"),
            ("lib/s.lua", """
                local function offer(resource, name, fn) AddEventHandler(('__cfx_export_%s_%s'):format(resource, name), function(answer) answer(fn) end) end
                offer('lib', 'Sum', function(a, b) return a + b end)
                offer('old-lib', 'Later', function(x) Wait(20) return 'later ' .. x end)
                """),
            ("user/fxmanifest.lua", Head + "dependency 'lib'\nserver_scripts { 's.lua', 's.js' }\n"),
            ("user/s.lua", """
                print('sum', exports.lib:Sum(2, 3), exports.lib.Sum(nil, 2, 5), exports['old-lib']:Later('on'))
                print('none', pcall(function() return exports.lib:Nothing() end))
                RegisterCommand('again', function() print('again', pcall(function() return exports.lib:Sum(1, 1) end)) end)
                """),
            ("user/s.js", "(async () => { console.log('js', exports.lib.Sum(4, 4), await exports['old-lib'].Later('js')); })();"));
        await Say("sum\t5\t7\tlater on");
        await Say("none\tfalse\t@user/s.lua:2: there is no export 'Nothing' in resource 'lib'");
        await Say("js 8 later js");
        ConsoleCommandProcessor.TryExecute("/resource stop lib", srv.Host, srv.Config);
        await Say("[script:lib] stopped");
        ConsoleCommandProcessor.TryExecute("/again", srv.Host, srv.Config);
        await Say("again\tfalse\t@user/s.lua:3: there is no export 'Sum' in resource 'lib'");
        ConsoleCommandProcessor.TryExecute("/resource start lib", srv.Host, srv.Config);
        await Task.Delay(300);
        ConsoleCommandProcessor.TryExecute("/again", srv.Host, srv.Config);
        await Say("again\ttrue\t2");
    }

    [Fact]
    public async Task JavaScript_RequiresTheFilesOfItsResource_AndSaysWhenItNeedsNode()
    {
        await using UdpTestServer srv = Open(
            ("js/fxmanifest.lua", Head + "server_script 'dist/main.js'\n"),
            ("js/dist/main.js", """
                const a = require('./lib/a.js'), again = require('./lib/a');
                console.log('files', a.name, a === again, a.more.value, require('/data.json').x);
                for (const bad of ['fs', 'node:sqlite', './gone.js', '../../other/x.js', './module.js'])
                    try { require(bad); console.log('no error', bad); } catch (e) { console.log('bad', bad, e.message); }
                """),
            ("js/lib/a.js", "exports.name = __filename + ' in ' + __dirname; exports.more = require('../lib/b.cjs');"), ("js/lib/b.cjs", "module.exports = { value: 7 };"), ("js/data.json", "{\"x\":3}"),
            ("js/module.js", "import { x } from 'node:fs';\nexport { x };\n"));
        await Say("files lib/a.js in lib true 7 3");
        await Say("bad node:sqlite require('node:sqlite') needs Node.js, and there is none here. Put");
        await Say("bad ./gone.js require('./gone.js'): there is no such file in the resource");
        await Say("bad ../../other/x.js require('../../other/x.js') needs Node.js, and there is none here: it is out of the resource.");
        await Say("bad ./module.js require('./module.js') needs Node.js, and there is none here: that file is one of its modules.");
        Assert.False(Said("no error"));
    }

    [Fact]
    public async Task AResourceThatRewritesItsList_StillReachesWhoJoinsLater()
    {
        await using UdpTestServer srv = Open(
            ("bag/fxmanifest.lua", Head + "server_script 's.lua'\nclient_script 'c.lua'\nfile 'data/items.lua'\n"), ("bag/c.lua", ""), ("bag/data/items.lua", "return {}"),
            ("bag/s.lua", "print('saved', SaveResourceFile('bag', 'data/items.lua', 'return { new = true }', -1), LoadResourceFile('bag', 'data/items.lua'))"));
        await Say("saved\ttrue\treturn { new = true }");
        ScriptClient c = await ScriptClient.EnterAsync(srv, "p", "P");
        await c.Until(() => c.Of(Services.Net.ScriptMessageKind.ResourceStart).Any(m => m.Name == "bag"), "it was not announced");
        Dictionary<string, string> files = await c.DownloadAsync(c.Of(Services.Net.ScriptMessageKind.ResourceStart).First(m => m.Name == "bag").Data);
        Assert.Equal("return {}", files["data/items.lua"]);
    }
}
