using System.IO;
using ScarlettServer.Services.Database;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>What the resources have at hand without installing anything: a database, and the resources that come with the server.</summary>
public sealed partial class ServerApiHost
{
    public DatabaseService Database { get; private set; } = default!;
    private string BaseResourcesDirectory => Path.Combine(BaseDirectory, "base-resources");

    private void InitDatabase(string dataDir) => Database = new DatabaseService(Path.Combine(dataDir, "resources.db"),
        name => _serverConvars.TryGetValue(name, out var set) ? set.Value : null, (level, text) => EmitLog(level, "database", $"[database] {text}"));

    private void WriteBaseResources()
    {
        Database.Enabled = _config.Database;
        if (BaseResources.IsOff(_config.BaseResources)) return;
        try { BaseResources.WriteTo(BaseResourcesDirectory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { EmitLog("WARN", "resources", $"The resources that come with the server could not be written: {ex.Message}"); }
    }

    /// <summary>After a scan: what the owner put there and cannot run here.</summary>
    private void TellReplaced()
    {
        foreach (string id in Resources.Replaced)
            EmitLog("INFO", "resources", $"'{id}' of your folder needs Node.js, that this server does not have: the one of Scarlett answers in its place, with the same names.");
    }

    /// <summary>Turns on or off the resources that come with the server, now and for the next times. A module, one of them, or all with null.</summary>
    public bool SetBaseResource(string? name, bool on, Action<Action> change)
    {
        IReadOnlyList<string> parts = name is null ? [] : BaseResources.PartsOf(name);
        if (name is not null && parts.Count == 0) return false;
        List<string> before = BaseRunning();
        change(() =>
        {
            if (parts.Any(BaseResources.IsRoleplay)) _config.GameMode = on ? BaseResources.RoleplayMode : IsRoleplay ? "freeroam" : _config.GameMode;
            if (name is null) _config.BaseResources = on ? "" : "off";
            else foreach (string part in parts) if (on || !BaseResources.IsRoleplay(part)) _config.BaseResources = BaseResources.With(_config.BaseResources, part, on);
        });
        if (on) WriteBaseResources();
        ApplyBase(before);
        FollowGameMode();
        return true;
    }

    private bool IsRoleplay => BaseResources.RoleplayMode.Equals(_config.GameMode, StringComparison.OrdinalIgnoreCase);

    /// <summary>The jobs, hunger and wounds are there when the mode of the server is roleplay, whoever changed it and from wherever.</summary>
    public void FollowGameMode()
    {
        if (WorldSync.GameMode != _config.GameMode) WorldSync.SetRules(_config.GameMode, _config.FriendlyFire, _config.ScopeRadiusMeters);
        bool wanted = BaseResources.IsOn(_config, BaseResources.Roleplay);
        if (Resources.Find(BaseResources.Roleplay) is not null && !Resources.IsBase(BaseResources.Roleplay))
        {
            // The owner has their own copy: it follows the mode too.
            if (Resources.IsRunning(BaseResources.Roleplay) != wanted) SetResourceRunning(BaseResources.Roleplay, wanted);
        }
        else if (Resources.IsBase(BaseResources.Roleplay) != wanted) ApplyBase(BaseRunning());
    }

    private List<string> BaseRunning() => Resources.GetAll().Where(r => r.Running && Resources.IsBase(r.Id)).Select(r => r.Id).ToList();

    private void ApplyBase(List<string> before)
    {
        foreach (string gone in before.Where(id => !BaseResources.IsOn(_config, id))) SetResourceRunning(gone, false);
        Resources.ScanAndReload();
        _world?.Post(() => _world?.RefreshHud());
        if (_world is null) return;
        IEnumerable<string> come = BaseResources.Names.Where(id => Resources.IsBase(id) && !before.Contains(id, StringComparer.OrdinalIgnoreCase));
        // Each one after the ones that it needs, as when the server starts.
        foreach (string id in InOrder(come.Select(Resources.GetParsedManifest).OfType<ParsedResourceManifest>()).Select(m => m.Id)) SetResourceRunning(id, true);
    }

    public string StateOfBase(string name) =>
        !BaseResources.IsOn(_config, name) ? "off" : Resources.IsBase(name) ? Resources.IsRunning(name) ? "on" : "stopped" : Resources.Find(name) is null ? "not loaded" : "the one of your folder";

    /// <summary>First what is turned on and off together, and then the others.</summary>
    public IReadOnlyList<string> FormatBaseResources() =>
    [
        .. BaseResources.Modules.Select(m => $"{m.Id}: {(m.Parts.Select(StateOfBase).Distinct().ToArray() is [var same] ? same : string.Join(", ", m.Parts.Select(p => $"{p} {StateOfBase(p)}")))}"),
        .. BaseResources.Names.Except(BaseResources.Modules.SelectMany(m => m.Parts)).Select(n => $"{n}: {StateOfBase(n)}"),
    ];

    /// <summary>Copies one to the folder of the owner, where it can be changed. From then on the copy is the one that runs.</summary>
    public string? CopyBaseResource(string name)
    {
        if (BaseResources.PartsOf(name) is not { Count: > 0 } parts) return null;
        foreach (string part in parts)
        {
            string from = Path.Combine(BaseResourcesDirectory, part), to = Path.Combine(Resources.DirectoryPath, part);
            if (Directory.Exists(to) || !Directory.Exists(from)) continue;
            foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(to, Path.GetRelativePath(from, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }
        List<string> running = [.. parts.Where(Resources.IsRunning)];
        foreach (string part in running) SetResourceRunning(part, false);
        Resources.ScanAndReload();
        foreach (string part in running) SetResourceRunning(part, true);
        return Path.Combine(Resources.DirectoryPath, parts[0]);
    }

    /// <summary>Runs a file of SQL that is in the folder of the server, as the ones that many resources bring.</summary>
    public void ImportSql(string file)
    {
        if (ManifestParser.SafePath(BaseDirectory, file) is not { } path) { EmitLog("WARN", "database", $"[database] There is no '{file}' in the folder of the server ({BaseDirectory})"); return; }
        string sql;
        try { sql = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { EmitLog("ERROR", "database", $"[database] {file}: {ex.Message}"); return; }
        Database.Submit(session => { session.Run(sql, SqlParameters.None, several: true); return null; }, (_, error) =>
            EmitLog(error is null ? "INFO" : "ERROR", "database", $"[database] {file}: {error ?? "imported"}"));
    }
}
