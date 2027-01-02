using System.IO;
using System.Net.Http;
using ScarlettServer.Services.Bazaar;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>ESX and QBCore from the page of the resources, with one button. They are in the bazaar as one thing, although each brings many resources.</summary>
public sealed partial class ServerApiHost
{
    private HttpClient? _frameworkSource;
    private IReadOnlyList<FrameworkSet> _sets = FrameworkSets.All;

    /// <summary>With others, and another way to reach them, for the tests.</summary>
    public void UseFrameworks(IReadOnlyList<FrameworkSet> sets, HttpClient http) => (_sets, _frameworkSource) = (sets, http);

    private FrameworkSet? FindSet(string id) => _sets.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private List<ResourceInfo> ResourcesOf(FrameworkSet set)
    {
        string home = Path.GetFullPath(_bazaarFiles.Home(set.Id)) + Path.DirectorySeparatorChar;
        return Resources.GetAll().Where(r => Resources.Find(r.Id) is { } f && Path.GetFullPath(f.Directory).StartsWith(home, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>The resources that came with a framework, each with the name of the framework.</summary>
    public Dictionary<string, string> FromFrameworks() => _sets.SelectMany(s => ResourcesOf(s).Select(r => (r.Id, s.Title))).ToDictionary(r => r.Id, r => r.Title, StringComparer.OrdinalIgnoreCase);

    /// <summary>The resource that says how a framework is, since the framework itself is only a folder. Null when this server does not have it.</summary>
    public ResourceInfo? CoreOf(string set) => FindSet(set) is { } s ? ResourcesOf(s).FirstOrDefault(r => r.Id.Equals(s.Core, StringComparison.OrdinalIgnoreCase)) : null;

    private async Task<string> InstallSetAsync(FrameworkSet set, IProgress<double>? progress, CancellationToken ct)
    {
        Resources.ScanAndReload();
        // Another one, or the same copied by hand: each has its own characters and its own money.
        if (Frameworks.FirstOrDefault(f => Resources.Find(f) is not null) is { } other) throw new BazaarRefusedException(BazaarRefusal.OneFramework, set.Title, other);
        await WithSetAsync(set, progress, ct, zip => Task.FromResult(_bazaarFiles.Install(set.Item, zip, several: true)));
        Resources.ScanAndReload();
        foreach (ResourceInfo r in ResourcesOf(set)) KeepWanted(r.Id, true);
        StartSet(set);
        return I18n.F(IsRunning && !InMaintenance ? "str.bz.set_installed_fmt" : "str.bz.set_installed_closed_fmt", set.Title, ResourcesOf(set).Count);
    }

    private async Task<string> UpdateSetAsync(FrameworkSet set, IProgress<double>? progress, CancellationToken ct)
    {
        BazaarChange change = await WithSetAsync(set, progress, ct, async zip =>
        {
            bool ran = Resources.IsRunning(set.Core);
            if (ran) await StopSetAsync(set);
            try { return _bazaarFiles.Update(set.Item, zip, several: true); }
            finally
            {
                Resources.ScanAndReload();
                if (ran) StartSet(set);
            }
        });
        return Told(change);
    }

    private async Task<string> RemoveSetAsync(FrameworkSet set)
    {
        List<ResourceInfo> had = ResourcesOf(set);
        bool ran = had.Any(r => Resources.IsRunning(r.Id));
        if (ran) await StopSetAsync(set);
        BazaarChange change;
        try { change = _bazaarFiles.Remove(set.Id); }
        catch when (ran)
        {
            StartSet(set);
            throw;
        }
        foreach (ResourceInfo r in had) KeepWanted(r.Id, true);
        Resources.ScanAndReload();
        return I18n.F("str.bz.set_removed_fmt", set.Title, Path.GetRelativePath(BaseDirectory, change.BackupFolder!));
    }

    /// <summary>All of them or none: the characters of a framework need the rest of its resources.</summary>
    public async Task<bool> SetFrameworkWantedAsync(string id, bool running)
    {
        if (FindSet(id) is not { } set) return false;
        foreach (ResourceInfo r in ResourcesOf(set)) KeepWanted(r.Id, running);
        if (running) StartSet(set);
        else await StopSetAsync(set);
        return true;
    }

    /// <summary>Their tables and their permissions once for all, and each one after the ones that it needs, as when the server starts.</summary>
    private void StartSet(FrameworkSet set)
    {
        List<ParsedResourceManifest> all = InOrder(ResourcesOf(set).Select(r => Resources.GetParsedManifest(r.Id)).OfType<ParsedResourceManifest>()).ToList();
        if (_resourcesOpen) Prepare([.. all.Select(m => (m, Resources.Find(m.Id)!.Value.Directory))]);
        foreach (ParsedResourceManifest m in all) SetResourceRunning(m.Id, true, prepared: true);
    }

    private async Task StopSetAsync(FrameworkSet set)
    {
        List<ResourceInfo> all = ResourcesOf(set);
        foreach (ResourceInfo r in all.Where(r => Resources.IsRunning(r.Id))) SetResourceRunning(r.Id, false);
        if (all.Count > 0) await StopAndWaitAsync(all[^1].Id);
    }

    private async Task<BazaarChange> WithSetAsync(FrameworkSet set, IProgress<double>? progress, CancellationToken ct, Func<string, Task<BazaarChange>> use)
    {
        string zip = _bazaarFiles.DownloadPath(set.Item);
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        EmitLog("INFO", "bazaar", $"[bazaar] {I18n.F("str.bz.set_downloading_fmt", set.Title, set.Homepage, set.License)}");
        try
        {
            await FrameworkSets.PackAsync(set, zip, _frameworkSource, progress, ct);
            Watcher.Expect(_bazaarFiles.Home(set.Id));
            return await use(zip);
        }
        finally { File.Delete(zip); }
    }
}
