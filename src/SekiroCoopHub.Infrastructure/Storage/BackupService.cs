using System.IO.Compression;
using System.Text;
using System.Text.Json;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Infrastructure.Storage;

public sealed class BackupService : IBackupService
{
    private const string ManifestEntry = "manifest.json";
    private const string SettingsEntry = "launcher-settings.dat";
    private const string ModIniEntry = "mod/sekiro_coop_settings.ini";
    private const string ReadmeEntry = "README.txt";

    private readonly AppPaths _paths;
    private readonly IAppSettingsStore _settingsStore;
    private readonly IAppLogger _logger;

    public BackupService(AppPaths paths, IAppSettingsStore settingsStore, IAppLogger logger)
    {
        _paths = paths;
        _settingsStore = settingsStore;
        _logger = logger;
    }

    public async Task<BackupEntry> CreateSettingsBackupAsync(
        LauncherSettings settings,
        ModInstallation mod,
        CancellationToken cancellationToken = default)
    {
        await _settingsStore.SaveAsync(settings, cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(_paths.BackupDirectory);
        var timestamp = DateTimeOffset.Now;
        var path = Path.Combine(_paths.BackupDirectory, $"settings-backup-{timestamp:yyyyMMdd-HHmmss}.zip");
        var counter = 2;
        while (File.Exists(path))
        {
            path = Path.Combine(_paths.BackupDirectory, $"settings-backup-{timestamp:yyyyMMdd-HHmmss}-{counter++}.zip");
        }

        var modIniIncluded = !string.IsNullOrWhiteSpace(mod.SettingsPath) && File.Exists(mod.SettingsPath);
        var manifest = new BackupManifest
        {
            Format = 1,
            CreatedUtc = timestamp,
            AppVersion = typeof(BackupService).Assembly.GetName().Version?.ToString() ?? "0.1.0",
            ModVersion = mod.Version,
            ModRootPath = mod.RootPath,
            GameDirectory = settings.GameDirectory,
            ModIniIncluded = modIniIncluded
        };

        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            var manifestEntry = archive.CreateEntry(ManifestEntry, CompressionLevel.NoCompression);
            await using (var stream = manifestEntry.Open())
            await using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                await writer.WriteAsync(JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }))
                    .ConfigureAwait(false);
            }

            var settingsEntry = archive.CreateEntry(SettingsEntry, CompressionLevel.Optimal);
            await using (var source = File.OpenRead(_settingsStore.SettingsFilePath))
            await using (var target = settingsEntry.Open())
            {
                await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            }

            if (modIniIncluded)
            {
                var iniEntry = archive.CreateEntry(ModIniEntry, CompressionLevel.Optimal);
                await using var source = File.OpenRead(mod.SettingsPath!);
                await using var target = iniEntry.Open();
                await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            }

            var readme = archive.CreateEntry(ReadmeEntry, CompressionLevel.NoCompression);
            await using (var stream = readme.Open())
            await using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                await writer.WriteAsync(
                    "Sekiro Co-op Zero settings backup\r\n" +
                    "================================\r\n\r\n" +
                    "Contains the Windows-DPAPI-protected launcher settings and, when present, Sekiro Co-op's\r\n" +
                    "sekiro_coop_settings.ini. The mod INI contains the shared co-op password in plain text because\r\n" +
                    "the mod itself requires that format. Store this archive securely and do not share it.\r\n\r\n" +
                    "Game saves are NOT included. Sekiro Co-op stores its save backups under:\r\n" +
                    $"{_paths.ModSaveBackupDirectory}\r\n").ConfigureAwait(false);
            }
        }

        var info = new FileInfo(path);
        _logger.Info("Backup",
            $"Created settings backup at {path} ({info.Length} bytes); mod INI included: {modIniIncluded}.");
        return new BackupEntry
        {
            FilePath = path,
            CreatedUtc = timestamp,
            SizeBytes = info.Length,
            DisplayName = Path.GetFileName(path)
        };
    }

    public Task<IReadOnlyList<BackupEntry>> ListBackupsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Directory.Exists(_paths.BackupDirectory))
        {
            return Task.FromResult<IReadOnlyList<BackupEntry>>(Array.Empty<BackupEntry>());
        }

        var entries = Directory.EnumerateFiles(_paths.BackupDirectory, "settings-backup-*.zip")
            .Select(path =>
            {
                var info = new FileInfo(path);
                return new BackupEntry
                {
                    FilePath = path,
                    CreatedUtc = info.LastWriteTime,
                    SizeBytes = info.Length,
                    DisplayName = info.Name
                };
            })
            .OrderByDescending(e => e.CreatedUtc)
            .ToList();
        return Task.FromResult<IReadOnlyList<BackupEntry>>(entries);
    }

    public async Task<BackupRestoreResult> RestoreSettingsBackupAsync(
        string backupPath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(backupPath))
        {
            throw new FileNotFoundException("The selected settings backup was not found.", backupPath);
        }

        var notes = new List<string>();
        var tempDirectory = Path.Combine(Path.GetTempPath(), "sekiro-coop-hub-restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            using var archive = ZipFile.OpenRead(backupPath);
            var manifestEntry = archive.GetEntry(ManifestEntry)
                ?? throw new InvalidDataException("The backup has no manifest.json.");
            BackupManifest manifest;
            await using (var stream = manifestEntry.Open())
            {
                manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(stream, cancellationToken: cancellationToken)
                    .ConfigureAwait(false)
                    ?? throw new InvalidDataException("The backup manifest is empty.");
            }

            if (manifest.Format != 1)
            {
                throw new InvalidDataException($"Unsupported backup format {manifest.Format}.");
            }

            var settingsEntry = archive.GetEntry(SettingsEntry)
                ?? throw new InvalidDataException("The backup has no launcher settings payload.");
            var settingsTemp = Path.Combine(tempDirectory, "settings.dat");
            await using (var source = settingsEntry.Open())
            await using (var target = File.Create(settingsTemp))
            {
                await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
            }

            var iniTemp = Path.Combine(tempDirectory, "sekiro_coop_settings.ini");
            var hasIni = manifest.ModIniIncluded && archive.GetEntry(ModIniEntry) is not null;
            if (hasIni)
            {
                var iniEntry = archive.GetEntry(ModIniEntry)!;
                if (iniEntry.Length > 1024 * 1024)
                {
                    throw new InvalidDataException("The backed-up mod INI is unexpectedly large.");
                }

                await using (var source = iniEntry.Open())
                await using (var target = File.Create(iniTemp))
                {
                    await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
                }

                var iniText = await File.ReadAllTextAsync(iniTemp, cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(iniText) || !iniText.Contains('='))
                {
                    throw new InvalidDataException("The backed-up mod INI does not look like a settings file.");
                }
            }

            var restored = await _settingsStore.ImportProtectedCopyAsync(settingsTemp, cancellationToken)
                .ConfigureAwait(false);
            notes.Add("Launcher settings were imported and DPAPI-validated for the current Windows user.");

            var modSettingsRestored = false;
            if (hasIni)
            {
                if (string.IsNullOrWhiteSpace(restored.ModRootPath) || !Directory.Exists(restored.ModRootPath))
                {
                    notes.Add("The backup contains a mod INI, but no valid mod folder is configured now. The INI was not restored.");
                    _logger.Warn("Backup", "Mod INI was present in the backup, but no valid mod folder is configured.");
                }
                else
                {
                    var target = Path.Combine(restored.ModRootPath, AppConstants.ModSettingsFileName);
                    if (File.Exists(target))
                    {
                        File.Copy(target, target + ".pre-restore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), overwrite: true);
                    }

                    var iniText = await File.ReadAllTextAsync(iniTemp, cancellationToken).ConfigureAwait(false);
                    await File.WriteAllTextAsync(target, iniText, new UTF8Encoding(false), cancellationToken)
                        .ConfigureAwait(false);
                    modSettingsRestored = true;
                    notes.Add("Sekiro Co-op's sekiro_coop_settings.ini was restored; the previous file was kept as a .pre-restore copy.");
                }
            }
            else
            {
                notes.Add("The backup did not contain a mod INI; only launcher settings were restored.");
            }

            if (!string.IsNullOrWhiteSpace(manifest.ModVersion))
            {
                notes.Add($"Backup was made with Sekiro Co-op {manifest.ModVersion}.");
            }

            _logger.Info("Backup", $"Restored settings backup {backupPath}. Mod INI restored: {modSettingsRestored}.");
            return new BackupRestoreResult
            {
                Settings = restored,
                Notes = notes,
                ModSettingsRestored = modSettingsRestored
            };
        }
        finally
        {
            try
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
            catch (Exception ex)
            {
                _logger.Warn("Backup", "Could not remove the restore staging folder.", ex);
            }
        }
    }

    private sealed class BackupManifest
    {
        public int Format { get; set; }
        public DateTimeOffset CreatedUtc { get; set; }
        public string AppVersion { get; set; } = string.Empty;
        public string? ModVersion { get; set; }
        public string? ModRootPath { get; set; }
        public string? GameDirectory { get; set; }
        public bool ModIniIncluded { get; set; }
    }
}
