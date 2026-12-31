using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Import;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Manifests of other platforms: what they say, which files they name, and in which units their resource speaks.</summary>
public sealed class CompatManifestTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "scarlett-manifest-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private string Folder(string name, params (string Path, string Content)[] files)
    {
        string dir = Path.Combine(_dir, name);
        Directory.CreateDirectory(dir);
        foreach ((string path, string content) in files)
        {
            string full = Path.Combine(dir, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
        return dir;
    }

    [Fact]
    public void Manifest_Runs_WithItsListsItsExtrasAndItsOwnCode()
    {
        ParsedResourceManifest m = ManifestParser.LoadFromFolder(Folder("Mi-Recurso", ("fxmanifest.lua", """
            fx_version 'cerulean'
            games { 'gta5', 'rdr3' }
            local langs = { 'en', 'es' }
            for _, l in ipairs(langs) do file('locales/' .. l .. '.json') end
            if #langs == 2 then server_script 'two.lua' else server_script 'other.lua' end
            client_scripts 'without-braces.lua'
            data_file 'DLC_ITYP_REQUEST' 'stream/a.ytyp'
            my_setting 'on' { speed = 12 }
            my_things { 'one', 'two', 'one' }
            description [[Two
            lines]]
            dependencies { '/server:5000', 'other' }
            provide 'esx'
            """)))!;
        Assert.Equal(("mi-recurso", "fxmanifest.lua"), (m.Id, m.SourceKind));
        Assert.Empty(m.Problems);
        Assert.Equal(["gta5", "rdr3"], m.Metadata.All("game"));
        Assert.Equal(["locales/en.json", "locales/es.json"], m.Files);
        Assert.Equal(["two.lua"], m.ServerScripts);
        Assert.Equal(["without-braces.lua"], m.ClientScripts);
        Assert.Equal("\"stream/a.ytyp\"", m.Metadata.At("data_file_extra", 0));
        Assert.Equal("""{"speed":12}""", m.Metadata.First("my_setting_extra"));
        Assert.Equal((3, "two", null), (m.Metadata.CountOf("my_thing"), m.Metadata.At("my_thing", 1), m.Metadata.At("my_thing", 3)));
        Assert.Contains("lines", m.Description);
        Assert.Equal(["esx"], m.Provides);
        Assert.Empty(ResourceGraphResolver.ResolveStartOrder([m]).MissingDependencies.Where(d => d.MissingDependency.StartsWith('/')));
    }

    [Fact]
    public void Manifest_WithAMistake_IsReadAsText_AndSaysTheLine()
    {
        ParsedResourceManifest m = ManifestParser.LoadFromFolder(Folder("pvp", ("fxmanifest.lua",
            "fx_version 'cerulean'\ngame 'gta6'\ndescription 'The players' commands: /one, /two and /three'\nserver_scripts {\n 'a.lua',\n 'b.lua' }\n")))!;
        Assert.Equal(["a.lua", "b.lua"], m.ServerScripts);
        Assert.Equal(ScriptDialect.Gta6, ResourceDialect.Decide(m, _ => null).Dialect);
        Assert.Contains("fxmanifest.lua:3:", Assert.Single(m.Problems));
    }

    [Fact]
    public void Manifest_CannotReachAnything_NorBlockTheServer()
    {
        // Every name that it does not have is a field, so asking for the system only writes a field down.
        ParsedResourceManifest m = ManifestParser.LoadFromFolder(Folder("bad", ("fxmanifest.lua", """
            seen(type(rawget(_G, 'io')) .. type(rawget(_G, 'os')) .. type(rawget(_G, 'load')) .. type(rawget(_G, 'ManifestText')) .. type(rawget(_G, 'debug')))
            TriggerEvent 'x'
            """)))!;
        Assert.Equal("nilnilnilnilnil", m.Metadata.First("seen"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        ParsedResourceManifest slow = ManifestParser.LoadFromFolder(Folder("slow", ("fxmanifest.lua", "server_script 'a.lua'\nwhile true do end")))!;
        ParsedResourceManifest big = ManifestParser.LoadFromFolder(Folder("big", ("fxmanifest.lua", "server_script 'a.lua'\nlocal t = 'x' while true do t = t .. t end")))!;
        Assert.InRange(clock.ElapsedMilliseconds, 0, 6000);
        Assert.Equal(["a.lua"], slow.ServerScripts);
        Assert.Single(slow.Problems);
        Assert.Single(big.Problems);
    }

    [Fact]
    public void OldName_AndThePersonalOnesOfVimp_AreResourcesToo()
    {
        ParsedResourceManifest old = ManifestParser.LoadFromFolder(Folder("old", ("__resource.lua", "resource_manifest_version '44febabe'\nui_page 'a.html'\nfiles { 'a.html' }"), ("a.html", "")))!;
        Assert.Equal(("__resource.lua", "a.html"), (old.SourceKind, old.UiPage));
        ParsedResourceManifest page = ManifestParser.LoadFromFolder(Folder("compass", ("vimp-resource.json", """{"kind":"page","title":"Compass","page":"web/index.html","version":"2.0.1"}"""),
            ("web/index.html", ""), ("web/js/a.js", ""), ("config.json", "{}"), ("README.md", "")))!;
        Assert.Equal(("Compass", "2.0.1", "web/index.html", true), (page.Name, page.Version, page.UiPage, page.FromVimp));
        Assert.Equal(["web/index.html", "web/js/a.js", "config.json"], page.Files);
        Assert.Null(ManifestParser.LoadFromFolder(Folder("nothing", ("vimp-resource.json", """{"kind":"server"}"""))));
        Assert.Null(ManifestParser.LoadFromFolder(Folder("broken", ("vimp-resource.json", "[1"))));
    }

    [Theory]
    [InlineData("*.lua", "a.lua")]
    [InlineData("**/*.lua", "a.lua,mod/b.lua,mod/deep/c.lua,mod/deep/init.lua,mod/init.lua")]
    [InlineData("mod/**/*.lua", "mod/b.lua,mod/deep/c.lua,mod/deep/init.lua,mod/init.lua")]
    [InlineData("mod/*/init.lua", "mod/deep/init.lua")]
    [InlineData("mod/**", "mod/b.lua,mod/deep/c.lua,mod/deep/init.lua,mod/init.lua,mod/x.txt")]
    [InlineData("./mod/?.lua", "mod/b.lua")]
    [InlineData("missing.lua", "missing.lua")]
    [InlineData("@other/lib/x.lua", "@other/lib/x.lua")]
    [InlineData("../*.lua", "")]
    [InlineData("mod/../../x.lua", "")]
    [InlineData("C:/x.lua", "")]
    public void Patterns_NameTheFilesInside_AndNeverOutside(string pattern, string expected)
    {
        string dir = Folder("globs", ("a.lua", ""), ("mod/b.lua", ""), ("mod/x.txt", ""), ("mod/init.lua", ""), ("mod/deep/c.lua", ""), ("mod/deep/init.lua", ""));
        File.WriteAllText(Path.Combine(_dir, "outside.lua"), "");
        Assert.Equal(expected, string.Join(',', ManifestParser.ExpandSafeGlobs(dir, [pattern])));
    }

    [Fact]
    public void Groups_HoldResources_AndMoreGroups()
    {
        Folder("[base]/chat", ("fxmanifest.lua", "version '1'"));
        Folder("[base]/[voice]/pma", ("fxmanifest.lua", "version '1'"));
        Folder("alone", ("fxmanifest.lua", "version '1'"));
        Folder("[other]/chat", ("fxmanifest.lua", "version '2'"));
        var packs = new ResourcePackService(_dir);
        packs.ScanAndReload();
        Assert.Equal(["[base]/[voice]/pma", "[base]/chat", "alone"], packs.GetAll().Select(r => r.FolderName).Where(f => !f.StartsWith("scarlett", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Equal(["chat", "pma"], packs.Named("[base]").Order());
        Assert.Equal(["pma"], packs.Named("[voice]"));
        Assert.Equal(["alone"], packs.Named("ALONE"));
        Assert.Empty(packs.Named("[none]"));
        Assert.Contains(ResourceConflictDetector.ValidateDirectory(_dir).Issues, i => i.Code == "duplicate_id" && i.ResourceId == "chat");
        Assert.Equal("[base]/[voice]/pma", ResourceFolders.FolderOf("[base]\\[voice]\\pma\\client\\a.lua"));
        Assert.Equal("", ResourceFolders.FolderOf("[base]"));
    }

    /// <summary>What there is when somebody unzips a set of resources here: esx_core-main/[core]/es_extended.</summary>
    [Fact]
    public void AFolderWithoutManifest_ThatHasResourcesInside_IsAGroupToo()
    {
        Folder("esx_core-main/[core]/es_extended", ("fxmanifest.lua", "version '1'"));
        Folder("esx_core-main/[SQL]", ("legacy.sql", "-- tables"));
        Folder("pack/inner/tool", ("fxmanifest.lua", "version '1'"));
        Folder("whole", ("fxmanifest.lua", "version '1'"));
        Folder("whole/example", ("fxmanifest.lua", "version '1'"));  // what a resource has inside is its own
        Folder("notes", ("readme.md", "nothing here"));
        var packs = new ResourcePackService(_dir);
        packs.ScanAndReload();
        Assert.Equal(["esx_core-main/[core]/es_extended", "pack/inner/tool", "whole"], packs.GetAll().Select(r => r.FolderName).Where(f => !f.StartsWith("scarlett", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Equal(["es_extended"], packs.Named("[core]"));
        Assert.Equal("esx_core-main/[core]/es_extended", ResourceFolders.FolderOf("esx_core-main\\[core]\\es_extended\\client\\a.lua", _dir));
        Assert.Equal("pack/inner/tool", ResourceFolders.FolderOf("pack/inner/tool/a.lua", _dir));
        Assert.Equal("whole", ResourceFolders.FolderOf("whole/example/a.lua", _dir));
        Assert.Equal("notes", ResourceFolders.FolderOf("notes/readme.md", _dir));

        ImportAnalysis a = ServerImport.Analyze(_dir);
        Assert.Equal(["es_extended", "tool", "whole"], a.Resources.Select(r => r.Id).Order(StringComparer.Ordinal));
        Assert.Contains(a.Server, n => n.Key == "str.import.noManifest" && n.Args[0].Contains("notes", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("game 'gta5'", null, false, "fivem")]
    [InlineData("game 'gta6'", null, false, "gta6")]
    [InlineData("game 'common'", null, false, "fivem")]
    [InlineData("game 'common'", "*=gta6", false, "gta6")]
    [InlineData("game 'gta5'", "*=gta6", false, "fivem")]
    [InlineData("game 'gta5'", null, true, "gta6")]
    [InlineData("scarlett_dialect 'fivem'", null, true, "fivem")]
    [InlineData("scarlett_dialect 'fivem'", "r=gta6,x=fivem", true, "gta6")]
    [InlineData("", "*=nonsense", false, "fivem")]
    public void Dialect_IsTheOneOfTheOwner_ThenOfTheManifest_ThenOfItsOrigin(string line, string? chosen, bool vimp, string expected)
    {
        string dir = Folder("r", ("fxmanifest.lua", line));
        if (vimp) File.WriteAllText(Path.Combine(dir, "vimp-resource.json"), """{"kind":"server"}""");
        (ScriptDialect d, string why) = ResourceDialect.Decide(ManifestParser.LoadFromFolder(dir)!, name => ResourceDialect.SettingFrom(chosen, name));
        Assert.Equal(expected, ResourceDialect.NameOf(d));
        Assert.NotEmpty(why);
    }

    [Fact]
    public void Dialects_AreKeptAsText()
    {
        string text = ResourceDialect.With(ResourceDialect.With("", "Police", "gta6"), "*", "fivem");
        Assert.Equal("*=fivem,Police=gta6", text);
        Assert.Equal("*=fivem", ResourceDialect.With(text, "police", "auto"));
    }

    [Fact]
    public void ServerCfg_FollowsOtherFiles_AndSaysWhichOneIsMissing()
    {
        ParsedServerCfg cfg = ServerCfgParser.Parse("exec more.cfg\nexec none.cfg\nensure [base]\nexec again.cfg",
            name => name switch { "more.cfg" => "set a 1\nensure chat\nexec deeper.cfg", "deeper.cfg" => "setr b \"two words\"", "again.cfg" => "exec again.cfg", _ => null });
        Assert.Equal(["chat", "[base]"], cfg.EnsureResources);
        Assert.Equal(("1", "two words"), (cfg.Convars["a"], cfg.Convars["b"]));
        Assert.Contains(cfg.Problems, p => p.Contains("none.cfg"));
        Assert.Contains(cfg.Problems, p => p.Contains("again.cfg"));  // it calls itself: cut, and not for ever
    }
}
