using System.IO.Compression;
using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Storage;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class ServerBackupTests
{
    [Fact]
    public void CreateBackup_UsesOnlineSqliteBackupWhileDatabaseIsOpen()
    {
        string root = Path.Combine(Path.GetTempPath(), "scarlett-backup-" + Guid.NewGuid().ToString("N"));
        string data = Path.Combine(root, "data");
        try
        {
            using var storage = new StructuredStorageService(data);
            Assert.Equal("sqlite3", storage.BackendName);
            storage.EnsureInitialized();
            storage.ExecuteNonQuery(
                "INSERT INTO kvp_store(ns, k, v, updated_ms) VALUES(?1, ?2, ?3, ?4);",
                "test", "key", "value", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

            ServerBackupEntry entry = ServerBackupService.CreateBackup(
                root, Path.Combine(root, "server-config.json"), "online-backup-test", 2);
            Assert.True(File.Exists(entry.FilePath));
            using ZipArchive zip = ZipFile.OpenRead(entry.FilePath);
            Assert.Contains(zip.Entries, e => e.FullName == "data/scarlett.db");
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { /* best effort */ }
        }
    }
}
