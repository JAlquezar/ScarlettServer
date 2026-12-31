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

    private readonly object _baseGate = new();  // the console, the panel and the web may change them at the same time

    /// <summary>A copy that the owner made with /base: it is theirs, and it goes on being a piece of its module.</summary>
    private bool IsCopy(string id) => StoppedResources.Has(_config.CopiedResources, id) && !Resources.IsBase(id);

    /// <summary>Turns on or off the resources that come with the server, now and for the next times. A module, one of them, or all with null.</summary>
    public bool SetBaseResource(string? name, bool on, Action<Action> change)
    {
        IReadOnlyList<string> parts = name is null ? [] : BaseResources.PartsOf(name);
        if (name is not null && parts.Count == 0) return false;
        lock (_baseGate)
        {
            List<string> before = BaseRunning();
            change(() =>
            {
                if (parts.Any(BaseResources.IsRoleplay)) _config.GameMode = on ? BaseResources.RoleplayMode : IsRoleplay ? "freeroam" : _config.GameMode;
                if (name is null) _config.BaseResources = on ? "" : "off";
                else foreach (string part in parts) if (on || !BaseResources.IsRoleplay(part)) _config.BaseResources = BaseResources.With(_config.BaseResources, part, on);
                // Turned on by hand: also what had been stopped by hand.
                if (on) foreach (string part in parts) _config.StoppedResources = StoppedResources.With(_config.StoppedResources, part, false);
            });
            if (on) WriteBaseResources();
            ApplyBase(before);
            FollowGameMode();
        }
        return true;
    }

    private bool IsRoleplay => BaseResources.RoleplayMode.Equals(_config.GameMode, StringComparison.OrdinalIgnoreCase);

    /// <summary>The jobs, hunger and wounds are there when the mode of the server is roleplay, whoever changed it and from wherever.</summary>
    public void FollowGameMode()
    {
        lock (_baseGate)
        {
            if (WorldSync.GameMode != _config.GameMode)
            {
                WorldSync.SetRules(_config.GameMode, _config.FriendlyFire, _config.ScopeRadiusMeters);
                UdpRelay?.BroadcastRaw($"WORLD:{WorldSync.SerializeCompactState()}");
            }
            if (Resources.Find(BaseResources.Roleplay) is not null && !Resources.IsBase(BaseResources.Roleplay)) FollowOwn(BaseResources.Roleplay);
            else if (Resources.IsBase(BaseResources.Roleplay) != BaseResources.IsOn(_config, BaseResources.Roleplay)) ApplyBase(BaseRunning());
        }
    }

    /// <summary>The one of the owner in the place of one of ours. What they stopped stays stopped.</summary>
    private void FollowOwn(string id)
    {
        bool wanted = !Resources.StaysStopped(id);
        if (Resources.IsRunning(id) != wanted) SetResourceRunning(id, wanted);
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
        foreach (string id in BaseResources.Names.Where(IsCopy)) if (Resources.Find(id) is not null) FollowOwn(id);
    }

    public string StateOfBase(string name) =>
        Resources.IsBase(name) ? !BaseResources.IsOn(_config, name) ? "off" : Resources.IsRunning(name) ? "on" : "stopped"
        : Resources.Find(name) is null ? BaseResources.IsOn(_config, name) ? "not loaded" : "off"
        : !BaseResources.IsOn(_config, name) && !Resources.IsRunning(name) ? "off" : "the one of your folder";

    /// <summary>First what is turned on and off together, and then the others.</summary>
    public IReadOnlyList<string> FormatBaseResources() =>
    [
        .. BaseResources.Modules.Select(m => $"{m.Id}: {(m.Parts.Select(StateOfBase).Distinct().ToArray() is [var same] ? same : string.Join(", ", m.Parts.Select(p => $"{p} {StateOfBase(p)}")))}"),
        .. BaseResources.Names.Except(BaseResources.Modules.SelectMany(m => m.Parts)).Select(n => $"{n}: {StateOfBase(n)}"),
    ];

    /// <summary>Copies one to the folder of the owner, where it can be changed. From then on the copy is the one that runs.</summary>
    /// <returns>The folders that are new, and the ones that were already there and stay as they are. Nothing if that name is not known.</returns>
    public (IReadOnlyList<string> Copied, IReadOnlyList<string> Already)? CopyBaseResource(string name, Action<Action> change)
    {
        if (BaseResources.PartsOf(name) is not { Count: > 0 } parts) return null;
        lock (_baseGate)
        {
            WriteBaseResources();
            List<string> copied = [], already = [];
            foreach (string part in parts)
            {
                string from = Path.Combine(BaseResourcesDirectory, part), to = Path.Combine(Resources.DirectoryPath, part);
                if (Directory.Exists(to) || (Resources.Find(part) is not null && !Resources.IsBase(part))) { already.Add(part); continue; }
                if (!Directory.Exists(from)) continue;
                foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                {
                    string target = Path.Combine(to, Path.GetRelativePath(from, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }
                copied.Add(part);
            }
            if (copied.Count == 0) return (copied, already);
            change(() => { foreach (string part in copied) _config.CopiedResources = StoppedResources.With(_config.CopiedResources, part, true); });
            List<string> running = [.. copied.Where(Resources.IsRunning)];
            foreach (string part in running) SetResourceRunning(part, false);
            Resources.ScanAndReload();
            foreach (string part in running) SetResourceRunning(part, true);
            return (copied, already);
        }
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
