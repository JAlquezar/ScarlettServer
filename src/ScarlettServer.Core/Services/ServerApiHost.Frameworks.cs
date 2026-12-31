using ScarlettServer.Services.Database;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>
/// What a server of FiveM needs written by hand before ESX or QBCore start: the order of the resources, their tables and their
/// permissions. Here it is done alone, and each thing has its switch: /db tables off and /frameworks off.
/// </summary>
public sealed partial class ServerApiHost
{
    private const string TablesTold = "scarlett:tables";
    /// <summary>The ones that give the characters, the money and the jobs to the rest. A server uses one.</summary>
    private static readonly string[] Frameworks = ["es_extended", "qb-core", "qbx_core"];
    /// <summary>Each command that they register gives its own permission, and each player gets the group of its character.</summary>
    private static readonly string[] FrameworkOrders = ["command.add_ace", "command.remove_ace", "command.add_principal", "command.remove_principal"];
    /// <summary>The staff of this server is also the staff that QBCore knows.</summary>
    private static readonly (string Child, string Parent)[] StaffOfQb = [("group.owner", "qbcore.god"), ("group.admin", "qbcore.admin"), ("group.mod", "qbcore.mod")];

    /// <summary>The loading screens that they bring.</summary>
    private static readonly string[] FrameworkScreens = ["esx_loadingscreen", "qb-loading"];

    private readonly List<string> _cfgOrder = [];

    public static bool IsFramework(string id) => Frameworks.Contains(id, StringComparer.OrdinalIgnoreCase);
    public static bool IsFrameworkScreen(string id) => FrameworkScreens.Contains(id, StringComparer.OrdinalIgnoreCase);
    /// <summary>The ones that are running now.</summary>
    public IReadOnlyList<string> FrameworksRunning => Frameworks.Where(Resources.IsRunning).ToList();

    /// <summary>First the ones of the server, then the ones of server.cfg as they are written there, and then the rest.</summary>
    private int TurnOf(string id) => Resources.IsBase(id) ? -1 : _cfgOrder.FindIndex(n => n.Equals(id, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at ? at : int.MaxValue;

    private IReadOnlyList<ParsedResourceManifest> InOrder(IEnumerable<ParsedResourceManifest> all) =>
        ResourceGraphResolver.ResolveStartOrder(all, m => Resources.Find(m.Id) is { } found ? ResourceUses.Of(m, found.Directory) : [], TurnOf).StartOrder;

    /// <summary>Before their scripts run, whether it is one or all of them.</summary>
    private void Prepare(IReadOnlyList<(ParsedResourceManifest Manifest, string Directory)> starting)
    {
        GiveFrameworkRules(starting.Select(s => s.Manifest.Id).Where(IsFramework).ToList());
        if (!_config.Database || !_config.DatabaseTables) return;
        List<MissingTables.Source> files = [.. MissingTables.Beside(Resources.DirectoryPath, starting.Select(s => s.Directory)), .. starting.SelectMany(s => MissingTables.Of(s.Manifest.Id, s.Directory))];
        if (files.Count == 0) return;
        Database.Submit(session => MissingTables.Make(session, files), (made, error) =>
        {
            if (error is not null) { EmitLog("ERROR", "database", $"[database] The tables of the resources could not be looked at: {error}"); return; }
            foreach (TablesMade t in made as IReadOnlyList<TablesMade> ?? []) TellTables(t);
        }, alone: true);
    }

    private void TellTables(TablesMade t)
    {
        if (t.Tables + t.Columns > 0)
            EmitLog("INFO", "database", $"[database] {t.Resource}: {t.File} was imported ({t.Tables} tables, {t.Columns} columns and {t.Rows} rows that were missing). Turn this off with /db tables off");
        foreach (string problem in t.Problems) EmitLog("WARN", "database", $"[database] {t.Resource}: {t.File}: {problem}");
        string key = $"{t.Resource}/{t.File}";
        if (t.Left == 0 || Kvp.GetString(TablesTold, key) is not null) return;
        Kvp.SetString(TablesTold, key, "told");
        EmitLog("INFO", "database", $"[database] {t.Resource}: {t.File} also adds rows to tables that you already had. If you never imported it, copy it next to the server and use /db import");
    }

    private void GiveFrameworkRules(IReadOnlyList<string> starting)
    {
        if (!_config.Frameworks) return;
        foreach (string id in starting)
        {
            (IReadOnlyList<AceRule> rules, _) = Ace.GetSnapshot();
            // What the owner wrote about it wins, also when it is a no.
            foreach (string order in FrameworkOrders.Where(o => !rules.Any(r => r.Principal == $"resource.{id}" && (r.AceObject == o || r.AceObject == "command")))) Ace.AddAce($"resource.{id}", order, persist: false);
            if (id.StartsWith("qb", StringComparison.OrdinalIgnoreCase)) foreach ((string child, string parent) in StaffOfQb) Ace.AddPrincipal(child, parent, persist: false);
            EmitLog("INFO", "resources", $"'{id}' may give permissions to its commands and its players, as it does in FiveM. Turn this off with /frameworks off");
        }
        List<string> all = Frameworks.Where(f => starting.Contains(f, StringComparer.OrdinalIgnoreCase) || Resources.IsRunning(f)).ToList();
        if (starting.Count > 0 && all.Count > 1)
            EmitLog("WARN", "resources", $"{string.Join(" and ", all)} are running at once. A server uses one: each has its own characters and its own money. Stop the other with /resource stop {all[^1]}");
    }

    public void SetFrameworks(bool on)
    {
        _config.Frameworks = on;
        if (on) GiveFrameworkRules(FrameworksRunning);
        else foreach (string id in Frameworks) foreach (string order in FrameworkOrders) Ace.RemoveAce($"resource.{id}", order, allowFilter: true, persist: false);
    }
}
