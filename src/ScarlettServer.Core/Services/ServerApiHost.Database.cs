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

    /// <summary>Turns on or off the resources that come with the server, now and for the next times.</summary>
    public bool SetBaseResource(string? name, bool on, Action<Action> change)
    {
        if (name is not null && !BaseResources.Names.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
        List<string> before = BaseRunning();
        change(() => _config.BaseResources = name is null ? on ? "" : "off" : BaseResources.With(_config.BaseResources, name, on));
        foreach (string gone in before.Where(id => !BaseResources.IsOn(_config.BaseResources, id))) SetResourceRunning(gone, false);
        if (on) WriteBaseResources();
        Resources.ScanAndReload();
        _world?.Post(() => _world?.RefreshHud());
        if (_world is null) return true;
        IEnumerable<string> come = BaseResources.Names.Where(id => Resources.IsBase(id) && !before.Contains(id, StringComparer.OrdinalIgnoreCase));
        // Each one after the ones that it needs, as when the server starts.
        foreach (string id in ResourceGraphResolver.ResolveStartOrder(come.Select(Resources.GetParsedManifest).OfType<ParsedResourceManifest>()).StartOrder.Select(m => m.Id)) SetResourceRunning(id, true);
        return true;

        List<string> BaseRunning() => Resources.GetAll().Where(r => r.Running && Resources.IsBase(r.Id)).Select(r => r.Id).ToList();
    }

    public IReadOnlyList<string> FormatBaseResources() => BaseResources.Names.Select(n =>
        $"{n}: {(!BaseResources.IsOn(_config.BaseResources, n) ? "off" : Resources.IsBase(n) ? Resources.IsRunning(n) ? "on" : "stopped" : Resources.Find(n) is null ? "not loaded" : "the one of your folder")}").ToList();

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
