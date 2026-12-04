using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Infrastructure.Storage;

public sealed class AppSettingsStore : IAppSettingsStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SekiroCoopHub.Settings.v1");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.General)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly AppPaths _paths;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public AppSettingsStore(AppPaths paths, IAppLogger logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public string SettingsFilePath => _paths.SettingsFile;

    public async Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return Normalize(new LauncherSettings());
            }

            var envelopeText = await File.ReadAllTextAsync(SettingsFilePath, cancellationToken).ConfigureAwait(false);
            return Normalize(DeserializeEnvelope(envelopeText));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await SaveCoreAsync(settings, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var backup = SettingsFilePath + ".reset-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
                File.Move(SettingsFilePath, backup);
                _logger.Warn("Settings", $"Settings reset; previous protected file moved to {backup}.");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ExportProtectedCopyAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                await SaveCoreAsync(new LauncherSettings(), cancellationToken).ConfigureAwait(false);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destinationPath))!);
            File.Copy(SettingsFilePath, destinationPath, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<LauncherSettings> ImportProtectedCopyAsync(
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var text = await File.ReadAllTextAsync(sourcePath, cancellationToken).ConfigureAwait(false);
            var settings = Normalize(DeserializeEnvelope(text));
            await SaveCoreAsync(settings, cancellationToken).ConfigureAwait(false);
            _logger.Info("Settings", "Imported and validated a DPAPI-protected settings copy.");
            return settings;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task SaveCoreAsync(LauncherSettings settings, CancellationToken cancellationToken)
    {
        var copy = Normalize(settings.Clone());
        copy.UpdatedUtc = DateTimeOffset.UtcNow;
        var json = JsonSerializer.Serialize(copy, JsonOptions);
        var protectedBytes = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(json), Entropy, DataProtectionScope.CurrentUser);
        var envelope = new SettingsEnvelope
        {
            Format = 1,
            Protection = "DPAPI-CurrentUser",
            SavedUtc = DateTimeOffset.UtcNow,
            Payload = Convert.ToBase64String(protectedBytes)
        };
        var envelopeJson = JsonSerializer.Serialize(envelope, JsonOptions);

        Directory.CreateDirectory(_paths.RoamingRoot);
        var temp = SettingsFilePath + ".tmp-" + Guid.NewGuid().ToString("N");
        await File.WriteAllTextAsync(temp, envelopeJson, new UTF8Encoding(false), cancellationToken)
            .ConfigureAwait(false);
        File.Move(temp, SettingsFilePath, overwrite: true);
        _logger.Debug("Settings", $"Saved protected settings to {SettingsFilePath}.");
    }

    private static LauncherSettings DeserializeEnvelope(string envelopeText)
    {
        SettingsEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<SettingsEnvelope>(envelopeText, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The settings file is not valid JSON.", ex);
        }

        if (envelope is null || string.IsNullOrWhiteSpace(envelope.Payload))
        {
            throw new InvalidDataException("The settings file has no protected payload.");
        }

        if (!string.Equals(envelope.Protection, "DPAPI-CurrentUser", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Unsupported settings protection: {envelope.Protection}.");
        }

        byte[] protectedBytes;
        try
        {
            protectedBytes = Convert.FromBase64String(envelope.Payload);
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException("The settings payload is not valid base64.", ex);
        }

        byte[] plaintext;
        try
        {
            plaintext = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidDataException(
                "Windows DPAPI could not decrypt the settings. They are tied to this Windows user account.", ex);
        }

        var settings = JsonSerializer.Deserialize<LauncherSettings>(plaintext, JsonOptions);
        if (settings is null)
        {
            throw new InvalidDataException("The decrypted settings payload was empty.");
        }

        return settings;
    }

    private static LauncherSettings Normalize(LauncherSettings settings)
    {
        settings.SchemaVersion = LauncherSettings.CurrentSchemaVersion;
        settings.PlayerName = LogSanitizer.Redact(settings.PlayerName ?? string.Empty).Trim();
        settings.Password ??= string.Empty;
        if (settings.UdpPort is < 1024 or > 65535)
        {
            settings.UdpPort = LauncherSettings.DefaultUdpPort;
        }

        if (settings.MaxPlayers is < AppConstants.MinimumPlayers or > AppConstants.MaximumPlayers)
        {
            settings.MaxPlayers = LauncherSettings.DefaultMaxPlayers;
        }

        settings.Profiles ??= new List<ModProfile>();
        settings.RecentHosts ??= new List<string>();
        settings.GameplayOverrides ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        settings.RecentHosts = settings.RecentHosts
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();
        settings.GameplayOverrides = new Dictionary<string, string>(
            settings.GameplayOverrides.Where(p => !string.IsNullOrWhiteSpace(p.Key)),
            StringComparer.OrdinalIgnoreCase);

        foreach (var profile in settings.Profiles)
        {
            if (profile.Id == Guid.Empty)
            {
                profile.Id = Guid.NewGuid();
            }

            profile.Name = string.IsNullOrWhiteSpace(profile.Name) ? "Profile" : profile.Name.Trim();
            profile.Password ??= string.Empty;
            profile.HostAddress ??= string.Empty;
            profile.PlayerName ??= string.Empty;
            profile.GameplayOverrides ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (profile.UdpPort is < 1024 or > 65535)
            {
                profile.UdpPort = LauncherSettings.DefaultUdpPort;
            }

            if (profile.MaxPlayers is < AppConstants.MinimumPlayers or > AppConstants.MaximumPlayers)
            {
                profile.MaxPlayers = LauncherSettings.DefaultMaxPlayers;
            }
        }

        return settings;
    }

    private sealed class SettingsEnvelope
    {
        public int Format { get; set; }
        public string Protection { get; set; } = string.Empty;
        public DateTimeOffset SavedUtc { get; set; }
        public string Payload { get; set; } = string.Empty;
    }
}
