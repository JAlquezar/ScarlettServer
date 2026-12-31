using System.Globalization;
using System.IO;

namespace ScarlettServer.Services.Bazaar;

/// <summary>
/// Puts, changes and takes away the folders of the bazaar, in resources/[bazaar]. Everything is made ready in another folder of the same disk and
/// changes places at the end: a failure leaves what there was. It does not start nor stop anything.
/// </summary>
/// <param name="has">Whether the server has a resource with that name, from anywhere.</param>
public sealed class BazaarInstaller(string resourcesDir, Func<string, bool> has)
{
    public const string Group = "[bazaar]";
    private const int KeptBackups = 3;
    private readonly string _work = Path.Combine(resourcesDir, ".bazaar");
    private readonly BazaarLedger _ledger = new(Path.Combine(resourcesDir, ".bazaar", "installed.json"));

    public string Home(string id) => Path.Combine(resourcesDir, Group, id);
    /// <summary>Where a package waits before it is opened.</summary>
    public string DownloadPath(BazaarItem item) => Path.Combine(_work, "tmp", $"{item.Id}-{item.Version}.zip");

    /// <summary>The ones that are still in their place: a folder that was deleted by hand is not installed any more.</summary>
    public IReadOnlyList<(string Id, string Version)> Installed() =>
        _ledger.Read().Where(e => Directory.Exists(Home(e.Key))).Select(e => (e.Key, e.Value.Version)).OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToList();

    /// <param name="several">A set of resources, as ESX.</param>
    public BazaarChange Install(BazaarItem item, string zip, bool several = false)
    {
        if (has(item.Id) || Directory.Exists(Home(item.Id))) throw new BazaarRefusedException(BazaarRefusal.NameTaken, item.Id);
        CheckNeeds(item);
        return Staged(item.Id, ready =>
        {
            BazaarPackage.Extract(zip, item.Id, ready, several);
            Dictionary<string, string> files = BazaarLedger.FilesOf(ready);
            Directory.CreateDirectory(Path.Combine(resourcesDir, Group));
            Directory.Move(ready, Home(item.Id));
            try { Remember(item, files); }
            catch { Directory.Delete(Home(item.Id), recursive: true); throw; }
            return new BazaarChange(item.Id, item.Version, [], null);
        });
    }

    public BazaarChange Update(BazaarItem item, string zip, bool several = false)
    {
        InstalledResource before = Entry(item.Id);
        CheckNeeds(item);
        return Staged(item.Id, ready =>
        {
            BazaarPackage.Extract(zip, item.Id, ready, several);
            Dictionary<string, string> files = BazaarLedger.FilesOf(ready);
            List<string> kept = BringOwn(item.Id, before, files, ready);
            string backup = BackupPath(item.Id, before.Version);
            Directory.Move(Home(item.Id), backup);
            try
            {
                Directory.Move(ready, Home(item.Id));
                Remember(item, files);
            }
            catch
            {
                if (Directory.Exists(Home(item.Id))) Directory.Delete(Home(item.Id), recursive: true);
                Directory.Move(backup, Home(item.Id));
                throw;
            }
            ForgetOldBackups(item.Id);
            return new BazaarChange(item.Id, item.Version, kept, backup);
        });
    }

    public BazaarChange Remove(string id)
    {
        InstalledResource entry = Entry(id);
        Dictionary<string, InstalledResource> all = _ledger.Read();
        string[] users = all.Where(e => e.Value.Needs.Contains(id, StringComparer.OrdinalIgnoreCase) && Directory.Exists(Home(e.Key))).Select(e => e.Key).ToArray();
        if (users.Length > 0) throw new BazaarRefusedException(BazaarRefusal.NeededBy, id, string.Join(", ", users));

        string backup = BackupPath(id, entry.Version);
        Directory.Move(Home(id), backup);
        all.Remove(id);
        try { _ledger.Write(all); }
        catch { Directory.Move(backup, Home(id)); throw; }
        ForgetOldBackups(id);
        return new BazaarChange(id, entry.Version, [], backup);
    }

    /// <summary>
    /// Brings to the new folder what is of the owner: the files that they changed and the ones that the resource wrote. Returns the changed ones
    /// whose new version is another, that is left beside.
    /// </summary>
    private List<string> BringOwn(string id, InstalledResource before, Dictionary<string, string> files, string ready)
    {
        var original = new Dictionary<string, string>(before.Files, StringComparer.OrdinalIgnoreCase);
        var kept = new List<string>();
        // Backwards, so that a "config.lua.new" of the time before does not take the place of the one of today.
        foreach ((string path, string now) in BazaarLedger.FilesOf(Home(id)).OrderByDescending(f => f.Key, StringComparer.Ordinal))
        {
            original.TryGetValue(path, out string? brought);
            if (now == brought) continue;  // as it came: the package decides
            string to = Path.Combine(ready, path.Replace('/', Path.DirectorySeparatorChar));
            if (files.TryGetValue(path, out string? next) && next != now && next != brought)
            {
                File.Move(to, to + ".new", overwrite: true);
                kept.Add(path);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(Home(id), path.Replace('/', Path.DirectorySeparatorChar)), to, overwrite: true);
        }
        kept.Sort(StringComparer.Ordinal);
        return kept;
    }

    private InstalledResource Entry(string id) =>
        _ledger.Read().TryGetValue(id, out InstalledResource? e) && Directory.Exists(Home(id)) ? e : throw new BazaarRefusedException(BazaarRefusal.NotInstalled, id);

    private void CheckNeeds(BazaarItem item)
    {
        string[] missing = item.Needs.Where(n => !has(n)).ToArray();
        if (missing.Length > 0) throw new BazaarRefusedException(BazaarRefusal.NeedsMissing, item.Id, string.Join(", ", missing));
    }

    private void Remember(BazaarItem item, Dictionary<string, string> files)
    {
        Dictionary<string, InstalledResource> all = _ledger.Read();
        all[item.Id] = new InstalledResource { Version = item.Version, Needs = item.Needs, Files = files };
        _ledger.Write(all);
    }

    private BazaarChange Staged(string id, Func<string, BazaarChange> work)
    {
        string turn = Path.Combine(_work, "tmp", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(turn);
        try { return work(Path.Combine(turn, id)); }
        finally { Directory.Delete(turn, recursive: true); }
    }

    private string BackupPath(string id, string version)
    {
        string root = Path.Combine(_work, "backup", id);
        Directory.CreateDirectory(root);
        return Path.Combine(root, $"{DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture)}-{version}");
    }

    private void ForgetOldBackups(string id)
    {
        foreach (string old in Directory.GetDirectories(Path.Combine(_work, "backup", id)).OrderByDescending(d => d, StringComparer.Ordinal).Skip(KeptBackups))
            Directory.Delete(old, recursive: true);
    }
}
