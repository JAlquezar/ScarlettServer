using System.IO;
using System.Net.Http;
using ScarlettServer.Services.Bazaar;
using ScarlettServer.Services.Resources;

namespace ScarlettServer.Services;

public enum BazaarAction { Install, Update, Remove }

/// <summary>What was done, or why it was not, in the language of the owner.</summary>
public sealed record BazaarOutcome(bool Ok, string Message);

/// <summary><paramref name="Installed"/> is the version that this server has, or null.</summary>
public sealed record BazaarRow(BazaarItem Item, string? Installed)
{
    public bool CanUpdate => Installed is not null && Installed != Item.Version
        && !(Version.TryParse(Installed, out Version? here) && Version.TryParse(Item.Version, out Version? there) && there < here);
}

/// <summary><paramref name="Others"/> came from the bazaar and the hub does not offer them any more: they go on, without updates.</summary>
public sealed record BazaarView(BazaarState State, string Reason, IReadOnlyList<BazaarRow> Rows, IReadOnlyList<(string Id, string Version)> Others)
{
    /// <summary>ESX and QBCore. They come from their own repositories, so they are here also when the hub does not answer.</summary>
    public IReadOnlyList<BazaarRow> Frameworks { get; init; } = [];
}

/// <summary>The bazaar in this server: what the hub offers, and putting it, changing it and taking it away with everything running.</summary>
public sealed partial class ServerApiHost
{
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(5);
    private readonly SemaphoreSlim _bazaarTurn = new(1);
    private BazaarInstaller _bazaarFiles = null!;
    private BazaarClient _bazaarHub = null!;
    private volatile IReadOnlyList<BazaarRow> _bazaarRows = [];

    /// <summary>The last list that was read, for the completion of the console.</summary>
    public IReadOnlyList<BazaarRow> KnownBazaar => _bazaarRows;

    /// <summary>The ones that this server brought from the bazaar. It is read from the disk.</summary>
    public HashSet<string> FromBazaar() => new(_bazaarFiles.Installed().Select(i => i.Id), StringComparer.OrdinalIgnoreCase);

    /// <summary>With another way to reach the hub, for the tests.</summary>
    public void UseBazaar(HttpClient? http = null)
    {
        _bazaarFiles = new BazaarInstaller(Resources.DirectoryPath, HasResource);
        _bazaarHub = new BazaarClient(Path.Combine(ServerConfigStore.DataDirectory(ConfigFilePath), "bazaar-hubs.json"), http);
    }

    private bool HasResource(string name) =>
        Resources.Find(name) is not null || (BaseResources.Names.Contains(name, StringComparer.OrdinalIgnoreCase) && BaseResources.IsOn(_config, name));

    public async Task<BazaarView> ListBazaarAsync(CancellationToken ct)
    {
        BazaarCatalog catalog = await _bazaarHub.FetchAsync(await HubUrlAsync(ct), ct);
        Dictionary<string, string> here = _bazaarFiles.Installed().ToDictionary(i => i.Id, i => i.Version, StringComparer.OrdinalIgnoreCase);
        // One that comes with the server is not offered: there is nothing to install.
        BazaarRow[] rows = catalog.Items.Where(i => here.ContainsKey(i.Id) || !Resources.IsBase(i.Id)).Select(i => new BazaarRow(i, here.GetValueOrDefault(i.Id))).ToArray();
        if (catalog.State == BazaarState.Ok) _bazaarRows = rows;
        return new BazaarView(catalog.State, catalog.Reason, rows, here.Where(h => FindSet(h.Key) is null && rows.All(r => !r.Item.Id.Equals(h.Key, StringComparison.OrdinalIgnoreCase))).Select(h => (h.Key, h.Value)).ToList())
            { Frameworks = [.. _sets.Select(s => new BazaarRow(s.Item, here.GetValueOrDefault(s.Id)))] };
    }

    /// <summary>Before the resources are read: the scripts of Scarlett that were installed are the ones of this server, if it brings newer ones.</summary>
    private void UpdateOfficials()
    {
        foreach ((string id, string version) in _bazaarFiles.Installed().Where(i => OfficialResources.IsNewer(OfficialResources.VersionOf(i.Id), i.Version)))
        {
            string zip = Path.Combine(ServerConfigStore.DataDirectory(ConfigFilePath), $"{id}-{Guid.NewGuid():N}.zip");
            try
            {
                BazaarChange change = _bazaarFiles.Update(OfficialResources.Pack(id, zip), zip);
                EmitLog("INFO", "bazaar", $"[bazaar] {Told(change)}");
            }
            catch (Exception ex) when (ex is BazaarRefusedException or IOException or UnauthorizedAccessException)
            {
                EmitLog("WARN", "bazaar", $"[bazaar] {I18n.F("str.bz.failed_fmt", id, ex.Message)}");  // the one of before goes on
            }
            finally { File.Delete(zip); }
        }
    }

    private static string Told(BazaarChange change)
    {
        string text = I18n.F("str.bz.updated_fmt", change.Id, change.Version);
        return change.KeptFiles.Count == 0 ? text : $"{text} {I18n.F("str.bz.kept_fmt", string.Join(", ", change.KeptFiles), string.Join(", ", change.KeptFiles.Select(f => f + ".new")))}";
    }

    private async Task<string> HubUrlAsync(CancellationToken ct) => await MasterBackendClient.ResolveEffectiveBackendUrlAsync(_config.MasterServerUrl, ct);

    /// <summary>The next key that the hub shows is believed. Only the owner decides it.</summary>
    public async Task TrustBazaarAsync(CancellationToken ct)
    {
        _bazaarHub.ForgetKey(await HubUrlAsync(ct));
        Logs.WriteAudit(_remoteActor.Value ?? "Console", "bazaar_trust", "*", "");
    }

    /// <summary>One change at a time. What can go wrong is a result: it only throws when <paramref name="ct"/> is cancelled.</summary>
    public async Task<BazaarOutcome> ChangeBazaarAsync(BazaarAction action, string id, IProgress<double>? progress, CancellationToken ct)
    {
        await _bazaarTurn.WaitAsync(ct);
        try
        {
            FrameworkSet? set = FindSet(id);
            string said = action switch
            {
                BazaarAction.Remove when set is not null => await RemoveSetAsync(set),
                BazaarAction.Update when set is not null => await UpdateSetAsync(set, progress, ct),
                BazaarAction.Install when set is not null => await InstallSetAsync(set, progress, ct),
                BazaarAction.Remove => await RemoveAsync(id),
                BazaarAction.Update => await UpdateAsync(id, progress, ct),
                _ => await InstallAsync(id, progress, ct),
            };
            Logs.WriteAudit(_remoteActor.Value ?? "Owner", "bazaar_" + action.ToString().ToLowerInvariant(), id, "");
            EmitLog("ADMIN", "bazaar", $"[bazaar] {said}");
            StateChanged?.Invoke();
            return new BazaarOutcome(true, said);
        }
        catch (Exception ex) when (ex is BazaarRefusedException or HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            string why = ex is BazaarRefusedException or InvalidDataException ? ex.Message : I18n.F("str.bz.failed_fmt", id, ex.Message);
            EmitLog("WARN", "bazaar", $"[bazaar] {why}");
            return new BazaarOutcome(false, why);
        }
        finally { _bazaarTurn.Release(); }
    }

    private async Task<string> InstallAsync(string id, IProgress<double>? progress, CancellationToken ct)
    {
        Resources.ScanAndReload();  // a folder that was copied by hand while the server was closed also counts
        IReadOnlyList<BazaarItem> offered = await OfferedAsync(id, ct);
        BazaarItem item = Pick(offered, id);
        var done = new List<BazaarItem>();
        await PutAsync(item, offered, done, progress, ct);
        foreach (BazaarItem one in done) KeepWanted(one.Id, one.Starts);
        Resources.ScanAndReload();
        CoreEconomy.ReloadFromResources(Resources);
        foreach (BazaarItem one in done.Where(d => d.Starts)) SetResourceRunning(one.Id, true);

        string text = I18n.F(!item.Starts ? "str.bz.installed_stopped_fmt" : IsRunning && !InMaintenance ? "str.bz.installed_fmt" : "str.bz.installed_closed_fmt", item.Id, item.Version);
        return done.Count > 1 ? $"{text} {I18n.F("str.bz.also_fmt", string.Join(", ", done.Where(d => d != item).Select(d => d.Id)))}" : text;
    }

    /// <summary>First what it needs, when the bazaar has it and the server does not.</summary>
    private async Task PutAsync(BazaarItem item, IReadOnlyList<BazaarItem> offered, List<BazaarItem> done, IProgress<double>? progress, CancellationToken ct)
    {
        foreach (string need in item.Needs.Where(n => !HasResource(n) && done.All(d => !d.Id.Equals(n, StringComparison.OrdinalIgnoreCase))))
            if (offered.FirstOrDefault(o => o.Id.Equals(need, StringComparison.OrdinalIgnoreCase)) is { } first && first != item)
            {
                await PutAsync(first, offered, done, null, ct);
                Resources.ScanAndReload();
            }
        await WithPackageAsync(item, progress, ct, zip => _bazaarFiles.Install(item, zip));
        done.Add(item);
    }

    private async Task<string> UpdateAsync(string id, IProgress<double>? progress, CancellationToken ct)
    {
        BazaarItem item = Pick(await OfferedAsync(id, ct), id);
        BazaarChange change = await WithPackageAsync(item, progress, ct, async zip =>
        {
            bool ran = Resources.IsRunning(item.Id);
            if (ran) await StopAndWaitAsync(item.Id);
            try { return _bazaarFiles.Update(item, zip); }
            finally
            {
                Resources.ScanAndReload();  // the new one, or the one of before if it could not be
                if (ran) SetResourceRunning(item.Id, true);
            }
        });
        CoreEconomy.ReloadFromResources(Resources);
        return Told(change);
    }

    private async Task<string> RemoveAsync(string id)
    {
        bool ran = Resources.IsRunning(id);
        if (ran && FromBazaar().Contains(id)) await StopAndWaitAsync(id);
        BazaarChange change;
        try { change = _bazaarFiles.Remove(id); }
        catch when (ran)
        {
            SetResourceRunning(id, true);
            throw;
        }
        KeepWanted(id, true);
        Resources.ScanAndReload();
        CoreEconomy.ReloadFromResources(Resources);
        return I18n.F("str.bz.removed_fmt", change.Id, Path.GetRelativePath(BaseDirectory, change.BackupFolder!));
    }

    private async Task<IReadOnlyList<BazaarItem>> OfferedAsync(string id, CancellationToken ct)
    {
        BazaarCatalog catalog = await _bazaarHub.FetchAsync(await HubUrlAsync(ct), ct);
        return catalog.State == BazaarState.Ok ? catalog.Items : throw new BazaarRefusedException(BazaarRefusal.NoCatalog, id, catalog.Reason);
    }

    private static BazaarItem Pick(IReadOnlyList<BazaarItem> offered, string id) =>
        offered.FirstOrDefault(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? throw new BazaarRefusedException(BazaarRefusal.NotOffered, id);

    private Task<BazaarChange> WithPackageAsync(BazaarItem item, IProgress<double>? progress, CancellationToken ct, Func<string, BazaarChange> use) =>
        WithPackageAsync(item, progress, ct, zip => Task.FromResult(use(zip)));

    private async Task<BazaarChange> WithPackageAsync(BazaarItem item, IProgress<double>? progress, CancellationToken ct, Func<string, Task<BazaarChange>> use)
    {
        string zip = _bazaarFiles.DownloadPath(item);
        try
        {
            await _bazaarHub.DownloadAsync(await HubUrlAsync(ct), item, zip, progress, ct);
            Watcher.Expect(_bazaarFiles.Home(item.Id));
            return await use(zip);
        }
        finally { File.Delete(zip); }
    }

    /// <summary>A resource writes its last things when it stops, and that happens in another thread: its folder waits for it.</summary>
    private async Task StopAndWaitAsync(string id)
    {
        SetResourceRunning(id, false);
        if (_world is not { } world) return;
        var gone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        world.Post(gone.SetResult);
        await Task.WhenAny(gone.Task, Task.Delay(StopLimit));
    }

    /// <summary>Starts or stops a resource because its owner says so, and the next times it will be the same. False when there is none.</summary>
    public bool SetResourceWanted(string id, bool running)
    {
        if (Resources.GetAll().FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is not { } found) return false;
        KeepWanted(found.Id, running);
        return SetResourceRunning(found.Id, running);
    }

    private void KeepWanted(string id, bool running)
    {
        if (StoppedResources.Has(_config.StoppedResources, id) != running) return;
        _config.StoppedResources = StoppedResources.With(_config.StoppedResources, id, !running);
        if (ConfigFilePath is not null) ServerConfigStore.Save(_config, ConfigFilePath);
    }
}
