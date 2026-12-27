using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ScarlettServer;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class ServerUpdaterAndTourTests
{
    [Fact]
    public async Task ApplyFromZipAsync_UpdatesFullTreeAndPreservesUserFiles()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"scarlett-srv-upd-test-{Guid.NewGuid():N}");
        string installDir = Path.Combine(tempRoot, "install");
        string payloadDir = Path.Combine(tempRoot, "payload");
        string zipPath = Path.Combine(tempRoot, "ScarlettServer-v2.5.0-win-x64.zip");

        try
        {
            Directory.CreateDirectory(installDir);
            Directory.CreateDirectory(Path.Combine(installDir, "data"));
            Directory.CreateDirectory(Path.Combine(installDir, "locales"));
            await File.WriteAllTextAsync(Path.Combine(installDir, "ScarlettServer.exe"), "old-exe");
            await File.WriteAllTextAsync(Path.Combine(installDir, "scarlett_script.dll"), "old-dll");
            await File.WriteAllTextAsync(Path.Combine(installDir, "locales", "es.json"), "{\"old\":true}");
            await File.WriteAllTextAsync(Path.Combine(installDir, "server-config.json"), "{\"ServerName\":\"MyKeep\"}");
            await File.WriteAllTextAsync(Path.Combine(installDir, "data", "players.db"), "user-db");

            Directory.CreateDirectory(Path.Combine(payloadDir, "locales"));
            await File.WriteAllTextAsync(Path.Combine(payloadDir, "ScarlettServer.exe"), "new-exe-v250");
            await File.WriteAllTextAsync(Path.Combine(payloadDir, "scarlett_script.dll"), "new-dll-v250");
            await File.WriteAllTextAsync(Path.Combine(payloadDir, "locales", "es.json"), "{\"new\":true}");

            ZipFile.CreateFromDirectory(payloadDir, zipPath);
            byte[] zipBytes = await File.ReadAllBytesAsync(zipPath);
            string sha = Convert.ToHexString(SHA256.HashData(zipBytes)).ToLowerInvariant();

            await ServerUpdater.ApplyFromZipAsync(zipPath, sha, zipBytes.LongLength, installDir);

            Assert.Equal("new-exe-v250", await File.ReadAllTextAsync(Path.Combine(installDir, "ScarlettServer.exe")));
            Assert.Equal("new-dll-v250", await File.ReadAllTextAsync(Path.Combine(installDir, "scarlett_script.dll")));
            Assert.Equal("{\"new\":true}", await File.ReadAllTextAsync(Path.Combine(installDir, "locales", "es.json")));

            // Backup files exist before cleanup and user data is untouched.
            Assert.True(File.Exists(Path.Combine(installDir, "ScarlettServer.exe.update-old")));
            Assert.Equal("{\"ServerName\":\"MyKeep\"}", await File.ReadAllTextAsync(Path.Combine(installDir, "server-config.json")));
            Assert.Equal("user-db", await File.ReadAllTextAsync(Path.Combine(installDir, "data", "players.db")));

            int cleaned = ServerUpdater.CleanupOldFiles(installDir);
            Assert.Equal(3, cleaned);
            Assert.False(File.Exists(Path.Combine(installDir, "ScarlettServer.exe.update-old")));
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ApplyFromZipAsync_RejectsShaMismatchAndZipSlip()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"scarlett-srv-sec-test-{Guid.NewGuid():N}");
        string installDir = Path.Combine(tempRoot, "install");
        Directory.CreateDirectory(installDir);
        await File.WriteAllTextAsync(Path.Combine(installDir, "ScarlettServer.exe"), "untouched");

        try
        {
            string badHashZip = Path.Combine(tempRoot, "badhash.zip");
            using (ZipArchive arc = ZipFile.Open(badHashZip, ZipArchiveMode.Create))
            {
                ZipArchiveEntry e = arc.CreateEntry("ScarlettServer.exe");
                using var w = new StreamWriter(e.Open(), Encoding.UTF8);
                w.Write("tampered");
            }

            await Assert.ThrowsAsync<InvalidDataException>(() =>
                ServerUpdater.ApplyFromZipAsync(badHashZip, new string('0', 64), 0, installDir));
            Assert.Equal("untouched", await File.ReadAllTextAsync(Path.Combine(installDir, "ScarlettServer.exe")));

            string slipZip = Path.Combine(tempRoot, "slip.zip");
            using (ZipArchive arc = ZipFile.Open(slipZip, ZipArchiveMode.Create))
            {
                ZipArchiveEntry e = arc.CreateEntry("../evil.txt");
                using var w = new StreamWriter(e.Open(), Encoding.UTF8);
                w.Write("pwn");
            }
            string slipSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(slipZip))).ToLowerInvariant();
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                ServerUpdater.ApplyFromZipAsync(slipZip, slipSha, 0, installDir));
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public void HeadlessArgs_And_ServerConfig_PersistTourAndAutoUpdateFlags()
    {
        HeadlessLaunchOptions opts = HeadlessServerHost.ParseArgs(["--headless", "--check-update", "--auto-update", "--tour"]);
        Assert.True(opts.CheckUpdateOnly);
        Assert.True(opts.AutoUpdate);
        Assert.True(opts.ForceTour);

        Assert.True(ServerUpdater.IsNewerTag("v2.4.0", "v2.5.0"));
        Assert.False(ServerUpdater.IsNewerTag("v2.5.0", "v2.4.0"));
        Assert.True(ServerUpdater.IsNewerTag("v2.9.0", "v2.10.0"));

        string tempCfg = Path.Combine(Path.GetTempPath(), $"scarlett-srv-cfg-{Guid.NewGuid():N}.json");
        try
        {
            var cfg = new ServerConfig
            {
                AutoCheckUpdates = false,
                OnboardingTourCompleted = true,
                OnboardingTourVersion = 3,
            };
            ServerConfigStore.Save(cfg, tempCfg);
            ServerConfig reloaded = ServerConfigStore.Load(tempCfg);
            Assert.False(reloaded.AutoCheckUpdates);
            Assert.True(reloaded.OnboardingTourCompleted);
            Assert.Equal(3, reloaded.OnboardingTourVersion);
        }
        finally
        {
            try { File.Delete(tempCfg); } catch { }
        }
    }

    [Fact]
    public void I18n_PartialDiskLocale_MergesWithEmbeddedKeys()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"scarlett-srv-i18n-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // Simulate an older disk locale file that lacks newer tour keys.
            File.WriteAllText(
                Path.Combine(tempDir, "es.json"),
                """
                {
                  "_meta": { "code": "es", "name": "Spanish", "nativeName": "Español", "authors": "OldDisk" },
                  "strings": {
                    "str.srv.start": "Arrancar custom"
                  }
                }
                """,
                Encoding.UTF8);

            I18n.Apply("es", tempDir);

            Assert.Equal("Arrancar custom", I18n.T("str.srv.start"));
            Assert.NotEqual("str.srv.tour_step1_title", I18n.T("str.srv.tour_step1_title"));
            Assert.NotEqual("str.srv.tour_skip", I18n.T("str.srv.tour_skip"));
        }
        finally
        {
            I18n.Apply("es");
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
