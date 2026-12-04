using System.Text;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Configuration;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;
using SekiroCoopHub.ModIntegration.Ini;

namespace SekiroCoopHub.ModIntegration;

public sealed class ModSettingsService : IModSettingsService
{
    private readonly IAppLogger _logger;

    public ModSettingsService(IAppLogger logger)
    {
        _logger = logger;
    }

    public async Task<ModSettingsSnapshot> ReadAsync(ModInstallation mod, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mod.SettingsPath) || !File.Exists(mod.SettingsPath))
        {
            return new ModSettingsSnapshot
            {
                FileExists = false,
                Path = mod.SettingsPath,
                Warnings = new[]
                {
                    "sekiro_coop_settings.ini does not exist yet. The launcher creates it when you prepare a session."
                }
            };
        }

        var text = await File.ReadAllTextAsync(mod.SettingsPath, cancellationToken).ConfigureAwait(false);
        var document = IniDocument.Parse(text);
        var values = document.Values;
        var warnings = new List<string>();
        foreach (var key in new[] { ModIniKeys.Password, ModIniKeys.Transport, ModIniKeys.UdpPort, ModIniKeys.MaxPlayers })
        {
            if (!values.ContainsKey(key))
            {
                warnings.Add($"The mod INI has no '{key}' key; the mod will use its built-in default.");
            }
        }

        return new ModSettingsSnapshot
        {
            FileExists = true,
            Path = mod.SettingsPath,
            Values = values,
            Warnings = warnings
        };
    }

    public Task<ModWriteResult> WriteHostAsync(
        ModInstallation mod,
        LauncherSettings settings,
        bool crackedInstall = false,
        CancellationToken cancellationToken = default)
    {
        var values = BuildConnectionValues(settings, hosting: true, out var error);
        if (values is null)
        {
            return Task.FromResult(ModWriteResult.Fail(error!));
        }

        AddGameplayValues(values, settings, crackedInstall);
        return WriteAsync(mod, values, cancellationToken);
    }

    public Task<ModWriteResult> WriteJoinAsync(
        ModInstallation mod,
        LauncherSettings settings,
        bool crackedInstall = false,
        CancellationToken cancellationToken = default)
    {
        var values = BuildConnectionValues(settings, hosting: false, out var error);
        if (values is null)
        {
            return Task.FromResult(ModWriteResult.Fail(error!));
        }

        AddGameplayValues(values, settings, crackedInstall);
        return WriteAsync(mod, values, cancellationToken);
    }

    public Task<ModWriteResult> WriteGameplayAsync(
        ModInstallation mod,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancellationToken = default)
    {
        var normalized = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        foreach (var pair in values)
        {
            if (!ModSettingCatalog.TryGet(pair.Key, out var definition))
            {
                errors.Add($"'{pair.Key}' is not a verified Sekiro Co-op setting.");
                continue;
            }

            if (!ModSettingCatalog.TryNormalize(definition, pair.Value, out var value, out var normalizeError))
            {
                errors.Add(normalizeError!);
                continue;
            }

            normalized[pair.Key] = value;
        }

        if (errors.Count > 0)
        {
            return Task.FromResult(ModWriteResult.Fail(string.Join(" ", errors)));
        }

        return WriteAsync(mod, normalized, cancellationToken);
    }

    private Dictionary<string, string>? BuildConnectionValues(
        LauncherSettings settings,
        bool hosting,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(settings.Password))
        {
            error = "Sekiro Co-op disables co-op while the password is empty. Enter a shared password first.";
            return null;
        }

        if (settings.Password.Length > 256 || settings.PlayerName.Length > 64)
        {
            error = "The password or player name is too long for the settings file.";
            return null;
        }

        if (settings.Password.Contains('\r') || settings.Password.Contains('\n') ||
            settings.PlayerName.Contains('\r') || settings.PlayerName.Contains('\n'))
        {
            error = "The password and player name cannot contain line breaks.";
            return null;
        }

        if (settings.UdpPort is < 1024 or > 65535)
        {
            error = "The UDP port must be between 1024 and 65535.";
            return null;
        }

        if (settings.MaxPlayers is < AppConstants.MinimumPlayers or > AppConstants.MaximumPlayers)
        {
            error = $"max_players must be between {AppConstants.MinimumPlayers} and {AppConstants.MaximumPlayers}.";
            return null;
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [ModIniKeys.Password] = settings.Password,
            [ModIniKeys.PlayerName] = settings.PlayerName.Trim(),
            [ModIniKeys.Transport] = TransportModes.ToIni(settings.DefaultTransport),
            [ModIniKeys.UdpPort] = settings.UdpPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [ModIniKeys.AutoConnect] = "0"
        };

        if (hosting)
        {
            // A host must not keep a joiner address: with auto_connect=0 the items decide,
            // but a stale address is still misleading and can be used by the UDP fallback.
            values[ModIniKeys.UdpHostAddress] = string.Empty;
            values[ModIniKeys.MaxPlayers] = settings.MaxPlayers.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return values;
        }

        var address = (settings.LastHostAddress ?? string.Empty).Trim();
        if (settings.DefaultTransport == TransportMode.Udp || address.Length > 0)
        {
            var parsed = EndpointParser.Parse(address, settings.UdpPort);
            if (!parsed.IsValid)
            {
                error = parsed.Error;
                return null;
            }

            values[ModIniKeys.UdpHostAddress] = parsed.Normalized;
            values[ModIniKeys.UdpPort] = parsed.Endpoint!.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            values[ModIniKeys.UdpHostAddress] = string.Empty;
        }

        return values;
    }

    private static void AddGameplayValues(
        Dictionary<string, string> values,
        LauncherSettings settings,
        bool crackedInstall)
    {
        // Pins for a fresh install: without them the INI has no entry and the mod falls back
        // to its own shipped defaults, which are wrong here - easy_talk_prompt = 1 hides the
        // NPC talk prompt (v1.0.11-beta issue #4), and native_session needs the SteamClient023
        // interface that cracked installs do not have. Values the user saved in Mod Settings
        // are applied after the pins and therefore win.
        if (!settings.GameplayOverrides.ContainsKey("easy_talk_prompt") &&
            ModSettingCatalog.TryGet("easy_talk_prompt", out var talkPrompt))
        {
            values[talkPrompt.Key] = ModSettingCatalog.EffectiveDefault(talkPrompt, crackedInstall);
        }

        if (crackedInstall &&
            !settings.GameplayOverrides.ContainsKey("native_session") &&
            ModSettingCatalog.TryGet("native_session", out var nativeSession))
        {
            values[nativeSession.Key] = ModSettingCatalog.EffectiveDefault(nativeSession, crackedInstall: true);
        }

        foreach (var pair in settings.GameplayOverrides)
        {
            if (!ModSettingCatalog.TryGet(pair.Key, out var definition))
            {
                continue;
            }

            if (ModSettingCatalog.TryNormalize(definition, pair.Value, out var normalized, out _))
            {
                values[definition.Key] = normalized;
            }
        }
    }

    private async Task<ModWriteResult> WriteAsync(
        ModInstallation mod,
        IReadOnlyDictionary<string, string> values,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(mod.SettingsPath))
        {
            return ModWriteResult.Fail("The mod installation has no settings path.");
        }

        try
        {
            var path = mod.SettingsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            IniDocument document;
            if (File.Exists(path))
            {
                var existing = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
                document = IniDocument.Parse(existing);
                var backup = path + ".bak";
                File.Copy(path, backup, overwrite: true);
            }
            else
            {
                document = IniDocument.Parse(
                    "; Sekiro Co-op settings generated by Sekiro Co-op Zero.\n" +
                    "; Missing keys use Sekiro Co-op's built-in defaults.\n" +
                    "; The mod re-reads this file about every 2 seconds.\n\n");
            }

            foreach (var pair in values)
            {
                var section = ModSettingCatalog.TryGet(pair.Key, out var definition)
                    ? definition.Section
                    : ModIniKeys.NetworkKeys.Contains(pair.Key)
                        ? ModSettingCatalog.NetworkSection
                        : null;
                document.Set(pair.Key, pair.Value, section);
            }

            var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            await File.WriteAllTextAsync(temp, document.ToText(), document.GetEncoding(), cancellationToken)
                .ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);

            _logger.Info("ModSettings",
                $"Updated {values.Count} Sekiro Co-op setting(s): {string.Join(", ", values.Keys.OrderBy(k => k))}. Values were not logged.");
            return ModWriteResult.Ok(values.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("ModSettings", "Could not write sekiro_coop_settings.ini.", ex);
            return ModWriteResult.Fail($"Could not write the mod settings: {ex.Message}");
        }
    }
}
