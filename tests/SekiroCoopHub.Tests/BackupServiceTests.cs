using System.IO.Compression;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Storage;

namespace SekiroCoopHub.Tests;

public sealed class BackupServiceTests
{
    [Fact]
    public async Task BackupRoundTripRestoresLauncherSettingsAndModIni()
    {
        using var temp = new TempDir();
        var paths = new AppPaths(temp.File("roaming"), temp.File("local"));
        var store = new AppSettingsStore(paths, new TestLogger());
        var service = new BackupService(paths, store, new TestLogger());

        var modRoot = temp.File("mods");
        Directory.CreateDirectory(modRoot);
        var iniPath = Path.Combine(modRoot, AppConstants.ModSettingsFileName);
        await File.WriteAllTextAsync(iniPath, "password = original-password\nudp_port = 28100\n");

        var settings = new LauncherSettings
        {
            PlayerName = "Wolf",
            Password = "original-password",
            ModRootPath = modRoot,
            UdpPort = 28100
        };
        var entry = await service.CreateSettingsBackupAsync(settings,
            new ModInstallation { RootPath = modRoot, SettingsPath = iniPath, Version = "1.0.11-beta" });

        Assert.True(File.Exists(entry.FilePath));
        Assert.Contains("settings-backup-", entry.DisplayName, StringComparison.Ordinal);
        using (var archive = ZipFile.OpenRead(entry.FilePath))
        {
            Assert.NotNull(archive.GetEntry("manifest.json"));
            Assert.NotNull(archive.GetEntry("launcher-settings.dat"));
            Assert.NotNull(archive.GetEntry("mod/sekiro_coop_settings.ini"));
            Assert.NotNull(archive.GetEntry("README.txt"));
        }

        await store.SaveAsync(new LauncherSettings { Password = "new-password", PlayerName = "Someone" });
        await File.WriteAllTextAsync(iniPath, "password = new-password\nudp_port = 28100\n");

        var result = await service.RestoreSettingsBackupAsync(entry.FilePath);

        Assert.True(result.ModSettingsRestored);
        Assert.Equal("original-password", result.Settings.Password);
        Assert.Equal("Wolf", result.Settings.PlayerName);
        Assert.Contains("original-password", await File.ReadAllTextAsync(iniPath), StringComparison.Ordinal);
        Assert.Contains("previous file was kept", string.Join(" ", result.Notes), StringComparison.Ordinal);
        Assert.Contains(Directory.GetFiles(modRoot, "*.pre-restore-*"),
            f => f.StartsWith(iniPath + ".pre-restore-", StringComparison.Ordinal));

        var backups = await service.ListBackupsAsync();
        Assert.Single(backups);
    }

    [Fact]
    public async Task RestoreRejectsArchiveWithoutManifest()
    {
        using var temp = new TempDir();
        var paths = new AppPaths(temp.File("roaming"), temp.File("local"));
        var service = new BackupService(paths, new AppSettingsStore(paths, new TestLogger()), new TestLogger());
        var zip = temp.File("bad.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("random.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("no manifest");
        }

        await Assert.ThrowsAsync<InvalidDataException>(() => service.RestoreSettingsBackupAsync(zip));
    }
}
