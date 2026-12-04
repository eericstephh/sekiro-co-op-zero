using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ModIntegration;

public sealed class ModProfileService : IModProfileService
{
    private readonly IModSettingsService _settingsService;
    private readonly IAppLogger _logger;

    public ModProfileService(IModSettingsService settingsService, IAppLogger logger)
    {
        _settingsService = settingsService;
        _logger = logger;
    }

    public ModProfile CreateFromCurrent(LauncherSettings settings, string name)
    {
        var profile = new ModProfile
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Profile" : name.Trim(),
            ModRootPath = settings.ModRootPath,
            Transport = settings.DefaultTransport,
            HostAddress = settings.LastHostAddress,
            UdpPort = settings.UdpPort,
            MaxPlayers = settings.MaxPlayers,
            PlayerName = settings.PlayerName,
            Password = settings.Password,
            GameplayOverrides = new Dictionary<string, string>(settings.GameplayOverrides, StringComparer.OrdinalIgnoreCase)
        };
        return profile;
    }

    public async Task ApplyAsync(
        LauncherSettings settings,
        ModProfile profile,
        ModInstallation mod,
        bool crackedInstall = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mod.DllPath) || !File.Exists(mod.DllPath))
        {
            throw new InvalidOperationException("Select a Sekiro Co-op folder that contains sekiro_coop.dll before applying a profile.");
        }

        settings.DefaultTransport = profile.Transport;
        settings.LastHostAddress = profile.HostAddress;
        settings.UdpPort = profile.UdpPort;
        settings.MaxPlayers = Math.Clamp(profile.MaxPlayers, AppConstants.MinimumPlayers, AppConstants.MaximumPlayers);
        settings.PlayerName = profile.PlayerName;
        settings.Password = profile.Password;
        settings.GameplayOverrides = new Dictionary<string, string>(
            profile.GameplayOverrides, StringComparer.OrdinalIgnoreCase);
        settings.ActiveProfileId = profile.Id.ToString("D");
        if (!string.IsNullOrWhiteSpace(profile.ModRootPath))
        {
            settings.ModRootPath = profile.ModRootPath;
        }

        if (!string.IsNullOrWhiteSpace(profile.Password))
        {
            var hosting = profile.Transport == TransportMode.Steam || string.IsNullOrWhiteSpace(profile.HostAddress);
            var result = hosting
                ? await _settingsService.WriteHostAsync(mod, settings, crackedInstall, cancellationToken).ConfigureAwait(false)
                : await _settingsService.WriteJoinAsync(mod, settings, crackedInstall, cancellationToken).ConfigureAwait(false);
            if (!result.Success)
            {
                throw new InvalidOperationException(result.Error);
            }
        }
        else
        {
            _logger.Warn("ModProfile",
                $"Applied profile '{profile.Name}' without writing the INI because its password is empty (co-op would be disabled).");
        }

        _logger.Info("ModProfile", $"Applied profile '{profile.Name}' ({(profile.Transport == TransportMode.Steam ? "Steam" : "UDP-capable")}).");
    }
}
