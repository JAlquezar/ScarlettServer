using System.IO;
using System.IO.Compression;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class ServerLogExporterTests
{
    [Fact]
    public void ServerLogExporter_BundlesRecentLogsAndRedactsAllSecrets()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"ss-logexp-{Guid.NewGuid():N}");
        string logsDir = Path.Combine(tmp, "logs");
        string dataDir = Path.Combine(tmp, "data");
        string outDir = Path.Combine(tmp, "out");
        Directory.CreateDirectory(logsDir);
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(outDir);

        try
        {
            string todayName = $"server-{DateTime.Now:yyyy-MM-dd}.log";
            string todayPath = Path.Combine(logsDir, todayName);
            File.WriteAllText(todayPath, "[2026-12-14 23:00:00.000] [INFO] [server] started\n");
            File.WriteAllText(Path.Combine(logsDir, "audit.log"), "[2026-12-14] actor=host action=kick\n");
            for (int i = 1; i <= 4; i++) File.WriteAllText(Path.Combine(logsDir, $"world-20261214-23000{i}.jsonl"), $"{{\"t\":{i}}}\n");
            File.WriteAllText(Path.Combine(dataDir, "server-identity.key"), "PRIVATE-ED25519-SERVER-KEY");

            var cfg = new ServerConfig
            {
                ServerName = "Export Test Server",
                AdminApiKey = "SECRET-ADMIN-KEY-123",
                PasswordSalt = "SECRET-SALT-456",
                PasswordHash = "SECRET-HASH-789",
                RconPassword = "SECRET-RCON-PASS",
                DiscordWebhookUrl = "https://discord.com/api/webhooks/123/SECRET-WEBHOOK",
            };

            // Simulate active ServerLogService holding today's log file open with FileShare.ReadWrite
            using var openStream = new FileStream(todayPath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            ServerLogExportResult res = ServerLogExporter.ExportServerLogsZip(
                tmp, cfg, liveConsoleText: "[23:00:01] [INFO] live line", outputDir: outDir);

            Assert.True(res.Ok);
            Assert.True(File.Exists(res.ZipPath));
            using ZipArchive zip = ZipFile.OpenRead(res.ZipPath);
            var entries = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);

            Assert.Contains("manifest.json", entries);
            Assert.Contains("server-config.redacted.json", entries);
            Assert.Contains($"logs/{todayName}", entries);
            Assert.Contains("logs/audit.log", entries);
            Assert.Contains("live-console.log", entries);
            // The newest ones of the world, whole: a program reads them, so nothing is added to them.
            Assert.Equal(["logs/world-20261214-230002.jsonl", "logs/world-20261214-230003.jsonl", "logs/world-20261214-230004.jsonl"], entries.Where(e => e.Contains("world")).Order());
            using (var world = new StreamReader(zip.GetEntry("logs/world-20261214-230004.jsonl")!.Open())) Assert.Equal("{\"t\":4}\n", world.ReadToEnd());
            Assert.DoesNotContain("data/server-identity.key", entries);

            using var cfgReader = new StreamReader(zip.GetEntry("server-config.redacted.json")!.Open());
            string redacted = cfgReader.ReadToEnd();
            Assert.DoesNotContain("SECRET-ADMIN-KEY-123", redacted);
            Assert.DoesNotContain("SECRET-SALT-456", redacted);
            Assert.DoesNotContain("SECRET-HASH-789", redacted);
            Assert.DoesNotContain("SECRET-RCON-PASS", redacted);
            Assert.DoesNotContain("SECRET-WEBHOOK", redacted);
            Assert.Contains("[redacted]", redacted);
        }
        finally
        {
            TestFolder.Delete(tmp);
        }
    }
}
