using System.IO;
using System.IO.Compression;
using ScarlettServer.Services;
using ScarlettServer.Services.Database;
using ScarlettServer.Services.Storage;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A backup is the database as it was in one moment, also while the resources write, and it comes back with the server open.</summary>
public sealed class BackupTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"ss-copies-{Guid.NewGuid():N}")).FullName;
    private string Data => Directory.CreateDirectory(Path.Combine(_dir, "data")).FullName;
    private string Live => Path.Combine(Data, "resources.db");

    public void Dispose() => TestFolder.Delete(_dir);

    private static void Run(ISqlSession s, string sql) => s.Run(sql, SqlParameters.None, several: true);
    private static long Count(ISqlSession s, string sql) => Convert.ToInt64(s.Run(sql, SqlParameters.None).Rows.Single()[0]);

    [Fact]
    public async Task ABackup_WhileSomebodyWrites_IsWhole()
    {
        using var writer = new SqliteSession(Live);
        Run(writer, "CREATE TABLE cash (id INT, amount INT, note TEXT); CREATE TABLE bank (id INT, amount INT, note TEXT); CREATE INDEX c ON cash (id); CREATE INDEX b ON bank (id)");
        int written = 0;
        bool stop = false;
        string note = new('x', 900);
        Task writing = Task.Run(() =>
        {
            // What is in one is in the other: one without the other is half a transaction.
            while (!Volatile.Read(ref stop))
            {
                int n = ++written;
                Run(writer, "BEGIN");
                for (int i = 0; i < 20; i++) Run(writer, $"INSERT INTO cash VALUES ({n}, {i}, '{note}'); INSERT INTO bank VALUES ({n}, {i}, '{note}')");
                if (n % 7 == 0) Run(writer, $"DELETE FROM cash WHERE id = {n / 2}; DELETE FROM bank WHERE id = {n / 2}");
                Run(writer, "COMMIT");
            }
        });
        var made = new List<(ServerBackupEntry Backup, int After)>();
        for (int i = 0; i < 6; i++)
        {
            await Task.Delay(120);
            int before = Volatile.Read(ref written) - 1;
            made.Add((ServerBackupService.CreateBackup(_dir, null, retentionCount: 0), before));
        }
        Volatile.Write(ref stop, true);
        await writing;

        foreach ((ServerBackupEntry backup, int after) in made)
        {
            Assert.Empty(backup.Problems);
            string to = Path.Combine(_dir, "out", Path.GetFileNameWithoutExtension(backup.FileName));
            ZipFile.ExtractToDirectory(backup.FilePath, to);
            Assert.Equal(["resources.db"], Directory.GetFiles(Path.Combine(to, "data")).Select(Path.GetFileName));
            using var copy = new SqliteSession(Path.Combine(to, "data", "resources.db"));
            Assert.Equal("ok", copy.Run("PRAGMA integrity_check", SqlParameters.None).Rows.Single()[0]);
            Assert.Equal(0, Count(copy, "SELECT COUNT(*) FROM (SELECT id, amount FROM cash EXCEPT SELECT id, amount FROM bank)"));
            Assert.Equal(Count(copy, "SELECT COUNT(*) FROM cash"), Count(copy, "SELECT COUNT(*) FROM bank"));
            Assert.True(Count(copy, "SELECT MAX(id) FROM cash") >= after, "what was already kept is not in the backup");
        }
        Assert.DoesNotContain(Directory.GetFiles(Path.Combine(_dir, "backups")), f => !f.EndsWith(".zip"));
    }

    [Fact]
    public void ItComesBack_WithTheDatabasesOpen()
    {
        string config = Path.Combine(_dir, "server-config.json");
        ServerConfigStore.Save(new ServerConfig { EnableMasterDirectory = false, EnableLanDiscovery = false, BaseResources = "off" }, config);
        using var host = new ServerApiHost(config);
        using var used = new SqliteSession(Live);
        host.Storage.UpsertKvp("ns", "key", "before", 1);
        host.Moderation.BanPlayer("bad", "Bad", null, "x", null, false);
        Run(used, "CREATE TABLE t (x INT); INSERT INTO t VALUES (1)");
        ServerBackupEntry made = host.MakeBackup("test", "test");

        host.Storage.UpsertKvp("ns", "key", "after", 2);
        host.Unban("bad");
        Run(used, "INSERT INTO t VALUES (2); CREATE TABLE later (x INT)");
        Assert.Empty(host.RestoreBackup(made.FilePath, "test"));
        Assert.Equal("before", host.Storage.GetKvp("ns", "key"));
        Assert.Equal("bad", Assert.Single(host.Moderation.GetActiveBans()).PlayerId);
        Assert.Equal(1, Count(used, "SELECT COUNT(*) FROM t"));
        Assert.Equal(0, Count(used, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'later'"));
        Run(used, "INSERT INTO t VALUES (3)");  // and it goes on
        Assert.DoesNotContain(Directory.GetFileSystemEntries(Path.Combine(_dir, "backups")), f => !f.EndsWith(".zip"));
        Assert.Contains(ServerBackupService.ListBackups(_dir), b => b.Note == "Auto-backup pre-restore");
    }

    /// <summary>The ones of before have the file as it was, with what was written last in another one.</summary>
    [Fact]
    public void ABackupOfBefore_ComesBackToo()
    {
        string old = Path.Combine(_dir, "old.zip");
        using (var used = new SqliteSession(Live))
        {
            Run(used, "CREATE TABLE t (x INT); INSERT INTO t VALUES (1), (2)");
            using ZipArchive zip = ZipFile.Open(old, ZipArchiveMode.Create);
            foreach (string name in new[] { "resources.db", "resources.db-wal" })
            {
                using var from = new FileStream(Path.Combine(Data, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using Stream to = zip.CreateEntry($"data/{name}").Open();
                from.CopyTo(to);
            }
            Run(used, "DELETE FROM t");
        }
        Assert.Empty(ServerBackupService.RestoreBackup(old, _dir, null));
        using var again = new SqliteSession(Live);
        Assert.Equal(2, Count(again, "SELECT COUNT(*) FROM t"));
    }

    [Fact]
    public void ADamagedDatabase_IsSaid_AndTheGoodBackupsAreKept()
    {
        using (var used = new SqliteSession(Live)) Run(used, "CREATE TABLE t (x TEXT); INSERT INTO t VALUES ('good')");
        ServerBackupEntry good = ServerBackupService.CreateBackup(_dir, null);
        using (FileStream f = File.OpenWrite(Live)) { f.Seek(4096, SeekOrigin.Begin); f.Write(Enumerable.Repeat((byte)0x5A, 4096).ToArray()); }
        File.WriteAllText(Path.Combine(Data, "bans.json"), "[]");

        ServerBackupEntry bad = ServerBackupService.CreateBackup(_dir, null, retentionCount: 1);
        Assert.Contains("resources.db: ", Assert.Single(bad.Problems));
        Assert.True(File.Exists(good.FilePath));
        using (ZipArchive zip = ZipFile.OpenRead(bad.FilePath)) Assert.NotNull(zip.GetEntry("data/bans.json"));

        // The good one takes the place of the damaged one, and the damaged one does not take the place of anything.
        Assert.Empty(ServerBackupService.RestoreBackup(good.FilePath, _dir, null));
        using (var again = new SqliteSession(Live)) Assert.Equal("good", again.Run("SELECT x FROM t", SqlParameters.None).Rows.Single()[0]);
        Assert.Single(ServerBackupService.RestoreBackup(bad.FilePath, _dir, null));
        using (var again = new SqliteSession(Live)) Assert.Equal("good", again.Run("SELECT x FROM t", SqlParameters.None).Rows.Single()[0]);
    }
}
