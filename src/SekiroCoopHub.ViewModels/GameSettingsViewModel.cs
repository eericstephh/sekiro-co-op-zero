using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Configuration;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

public sealed partial class GameSettingsViewModel : PageViewModel
{
    private readonly IAppSettingsStore _settingsStore;
    private readonly IGameDetectionService _gameDetection;
    private readonly IModInstallationService _modInstallation;
    private readonly IModSettingsService _modSettings;
    private readonly IGameLaunchService _launchService;
    private readonly IStandaloneGameLaunchService _standaloneLaunch;
    private readonly ISteamIntegrationService _steamIntegration;
    private readonly IModCompatibilityService _compatibility;
    private readonly IBackupService _backups;
    private readonly IFileDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly IUserDialogService _userDialogs;
    private readonly AppPaths _paths;
    private readonly IUiDispatcher _dispatcher;
    private LauncherSettings _settings = new();
    private GameInstallation? _game;
    private ModInstallation? _mod;

    public GameSettingsViewModel(
        IAppSettingsStore settingsStore,
        IGameDetectionService gameDetection,
        IModInstallationService modInstallation,
        IModSettingsService modSettings,
        IGameLaunchService launchService,
        IStandaloneGameLaunchService standaloneLaunch,
        ISteamIntegrationService steamIntegration,
        IModCompatibilityService compatibility,
        IBackupService backups,
        IFileDialogService dialogs,
        IShellService shell,
        IUserDialogService userDialogs,
        AppPaths paths,
        IUiDispatcher dispatcher,
        IAppLogger logger) : base(logger)
    {
        _settingsStore = settingsStore;
        _gameDetection = gameDetection;
        _modInstallation = modInstallation;
        _modSettings = modSettings;
        _launchService = launchService;
        _standaloneLaunch = standaloneLaunch;
        _steamIntegration = steamIntegration;
        _compatibility = compatibility;
        _backups = backups;
        _dialogs = dialogs;
        _shell = shell;
        _userDialogs = userDialogs;
        _paths = paths;
        _dispatcher = dispatcher;
    }

    public override string PageKey => "settings";
    public override string NavLabel => "Game Settings";
    public override string NavHint => "Install & launch";
    public override string NavWatermark => "SETTINGS";
    public override string NavGlyph => "\uE713";
    public override string NavDescription => "Install, launch, backups";
    public override string Title => "Game Settings";
    public override string Subtitle =>
        "Separate installation, Steam, and multiplayer compatibility, then choose how to launch.";

    public ObservableCollection<ModSettingItemViewModel> GameplaySettings { get; } = new();
    public ObservableCollection<ModSettingItemViewModel> DisplaySettings { get; } = new();
    public ObservableCollection<ModSettingItemViewModel> AdvancedSettings { get; } = new();
    public ObservableCollection<BackupEntry> Backups { get; } = new();
    public ObservableCollection<string> ModWarnings { get; } = new();

    [ObservableProperty] private string installationStatus = "Not checked";
    [ObservableProperty] private string installationDetail = string.Empty;
    [ObservableProperty] private StatusTone installationTone = StatusTone.Neutral;
    [ObservableProperty] private string executablePath = "Not detected";
    [ObservableProperty] private string executableStatus = "Not found";
    [ObservableProperty] private string executableVersion = "Not available";
    [ObservableProperty] private string versionDetail = string.Empty;
    [ObservableProperty] private string gameBuild = "Unknown";
    [ObservableProperty] private string gameBuildDetail = string.Empty;
    [ObservableProperty] private string standaloneAvailability = "Unavailable";
    [ObservableProperty] private string gamePath = "Not detected";

    [ObservableProperty] private string steamInstallStatus = "Not checked";
    [ObservableProperty] private string steamProcessStatus = "Not checked";
    [ObservableProperty] private string steamManifestStatus = "Not checked";
    [ObservableProperty] private string steamBuild = "unknown";
    [ObservableProperty] private string steamNote = string.Empty;
    [ObservableProperty] private StatusTone steamTone = StatusTone.Neutral;

    [ObservableProperty] private string modStatus = "Not inspected";
    [ObservableProperty] private string modDetail = string.Empty;
    [ObservableProperty] private StatusTone modTone = StatusTone.Neutral;
    [ObservableProperty] private string multiplayerStatus = "Not evaluated";
    [ObservableProperty] private string multiplayerDetail = string.Empty;
    [ObservableProperty] private StatusTone multiplayerTone = StatusTone.Neutral;
    [ObservableProperty] private string detectedGameVersion = "Unknown";
    [ObservableProperty] private string detectedGameBuild = "Unknown";
    [ObservableProperty] private string compatibilityStateLabel = "Unknown";
    [ObservableProperty] private string modSettingsStatus = "Not created yet";
    [ObservableProperty] private string me3Status = "Not checked";

    [ObservableProperty] private bool canLaunchStandalone;
    [ObservableProperty] private string standaloneCompatibilityNote = string.Empty;
    [ObservableProperty] private string standaloneLaunchMessage = string.Empty;
    [ObservableProperty] private bool canLaunchModded;
    [ObservableProperty] private string modLaunchBlockers = string.Empty;
    [ObservableProperty] private string moddedLaunchMessage = string.Empty;

    [ObservableProperty] private string modSettingsPath = "Not created yet";
    [ObservableProperty] private string settingsSourceNote = "Values shown are Sekiro Co-op defaults.";
    [ObservableProperty] private BackupEntry? selectedBackup;
    [ObservableProperty] private string backupSummary = "No settings backup has been created in this session.";
    [ObservableProperty] private string backupFolder = string.Empty;

    public string RequiredGameVersion => "Steam 1.06 (Sekiro Co-op target)";

    public string StandaloneDescription =>
        "Starts the validated sekiro.exe directly. Does not load the multiplayer mod, does not write mod " +
        "configuration, and does not require Steam to be running.";

    public string ModdedDescription =>
        "Starts Sekiro with Sekiro Co-op through me3. For Steam installs: requires a compatible game, a complete " +
        "mod install, me3, a prepared host or join configuration, and Steam running. For cracked installs: Steam is " +
        "not required and the build catalog is bypassed; me3 injects sekiro_coop.dll from the mod folder before the " +
        "game runs.";

    public string SaveNote =>
        "Saving writes only the gameplay, display and advanced keys shown here. Connection values (password, " +
        "transport, host address, UDP port, player limit) stay owned by the Host Game and Join Game pages.";

    public string AdvancedNote =>
        "Native sync settings must match on every PC and are read at game start. Changing them during a session " +
        "does not reconfigure a connection that is already open.";

    public string BackupNote =>
        "Backups include the DPAPI-protected launcher settings and the mod INI. The mod INI stores the shared " +
        "password in plain text because Sekiro Co-op requires that; keep archives private. Game saves are not included.";

    public override async Task OnNavigatedToAsync()
    {
        await RunGuardedAsync(LoadAsync, "Settings", "Reading installation and mod settings...");
    }

    public override Task OnNavigatedFromAsync() => Task.CompletedTask;

    private async Task LoadAsync()
    {
        _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
        var game = await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
        var mod = await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
        var steam = await _steamIntegration.InspectAsync(game).ConfigureAwait(true);
        var compatibility = _compatibility.Evaluate(game, mod);
        var me3 = _launchService.ResolveMe3(_settings.Me3Path);
        var snapshot = await _modSettings.ReadAsync(mod).ConfigureAwait(true);
        var backups = await _backups.ListBackupsAsync().ConfigureAwait(true);
        _game = game;
        _mod = mod;

        await _dispatcher.InvokeAsync(() =>
        {
            ApplyInstallation(game);
            ApplySteam(steam, game);
            ApplyCompatibility(game, mod, compatibility, me3);
            ApplyModSettings(mod, snapshot);
            RebuildSettingItems(snapshot);

            Backups.Clear();
            foreach (var backup in backups)
            {
                Backups.Add(backup);
            }

            SelectedBackup = Backups.FirstOrDefault();
            BackupFolder = _paths.BackupDirectory;
            if (Backups.Count > 0)
            {
                BackupSummary = $"{Backups.Count} backup(s); newest {Backups[0].CreatedUtc.ToLocalTime():g}.";
            }
        }).ConfigureAwait(true);
    }

    private void ApplyInstallation(GameInstallation game)
    {
        InstallationStatus = game.InstallationStatusTitle;
        InstallationDetail = game.InstallationStatusDetail;
        InstallationTone = game.InstallationStatus switch
        {
            GameInstallationStatus.ReadyToLaunch => StatusTone.Success,
            GameInstallationStatus.ExecutableInvalid => StatusTone.Error,
            GameInstallationStatus.ExecutableMissing => StatusTone.Error,
            GameInstallationStatus.InstallationDetected => StatusTone.Warning,
            _ => StatusTone.Warning
        };

        ExecutablePath = game.ExecutablePath ?? "Not found";
        ExecutableStatus = game.ExecutableStatusDisplay;
        ExecutableVersion = game.ExecutableMetadataDisplay;
        VersionDetail = game.VersionDetectionDetail ?? GameVersionEvidence.None.Detail;
        GameBuild = game.GameBuildDisplay;
        GameBuildDetail = string.IsNullOrWhiteSpace(game.GameBuildMethod)
            ? game.GameBuildDetail ?? GameBuildEvidence.Unknown.Detail
            : $"{game.GameBuildMethod}: {game.GameBuildDetail}";
        StandaloneAvailability = game.StandaloneLaunchDisplay;
        GamePath = game.GameDirectory ?? "Not detected";
        CanLaunchStandalone = game.InstallationStatus == GameInstallationStatus.ReadyToLaunch;
        StandaloneCompatibilityNote = BuildStandaloneNote(game);
        StandaloneLaunchMessage = string.Empty;
    }

    private static string BuildStandaloneNote(GameInstallation game)
    {
        if (game.InstallationStatus != GameInstallationStatus.ReadyToLaunch)
        {
            return "Standalone launch needs a validated sekiro.exe in the selected game folder.";
        }

        if (game.IsCrackedInstall)
        {
            return "Cracked installation detected. Standalone launch starts sekiro.exe directly. " +
                "The separate \"Launch with Sekiro Co-op\" action loads the mod through me3, so no DLL has to be copied into the game folder.";
        }

        var prefix = "This build can start directly without Steam running or a Steam manifest. ";
        return prefix + game.Compatibility switch
        {
            GameCompatibility.Supported =>
                "A trusted build catalog entry verified it as compatible; the multiplayer mod is not loaded by this action.",
            GameCompatibility.Unsupported =>
                "A trusted build catalog entry verified it as unsupported by Sekiro Co-op, so multiplayer is unavailable.",
            _ =>
                "The actual game build and multiplayer compatibility remain unknown, so only standalone launch is available."
        };
    }

    private void ApplySteam(SteamIntegration steam, GameInstallation game)
    {
        if (game.IsCrackedInstall)
        {
            SteamInstallStatus = "Cracked installation";
            SteamProcessStatus = "Not required (cracked)";
            SteamManifestStatus = "Not applicable";
            SteamBuild = "unknown (cracked)";
            SteamNote = "This is a cracked installation. Steam is not required for standalone or modded launch.";
            SteamTone = StatusTone.Success;
        }
        else
        {
            SteamInstallStatus = steam.InstallationLabel;
            SteamProcessStatus = steam.ProcessLabel;
            SteamManifestStatus = steam.ManifestLabel;
            SteamBuild = steam.BuildLabel;
            SteamNote = $"{steam.Summary} {steam.IndependenceNote}";
            SteamTone = steam.ManifestFound ? StatusTone.Success : StatusTone.Warning;
        }
    }

    private void ApplyCompatibility(
        GameInstallation game,
        ModInstallation mod,
        MultiplayerCompatibility compatibility,
        Me3Resolution me3)
    {
        ModStatus = mod.StatusTitle;
        ModDetail = mod.StatusDetail;
        ModTone = mod.Compatibility switch
        {
            ModCompatibility.Compatible => StatusTone.Success,
            ModCompatibility.Incomplete => StatusTone.Warning,
            ModCompatibility.Unsupported => StatusTone.Error,
            _ => StatusTone.Warning
        };

        MultiplayerStatus = compatibility.Title;
        MultiplayerDetail = compatibility.Detail;
        MultiplayerTone = compatibility.State switch
        {
            MultiplayerCompatibilityState.Compatible => StatusTone.Success,
            MultiplayerCompatibilityState.UnsupportedGameVersion => StatusTone.Error,
            MultiplayerCompatibilityState.ModNotInstalled => StatusTone.Error,
            MultiplayerCompatibilityState.ModFilesIncomplete => StatusTone.Error,
            _ => StatusTone.Warning
        };
        DetectedGameVersion = game.ExecutableMetadataDisplay;
        DetectedGameBuild = game.GameBuildDisplay;
        CompatibilityStateLabel = compatibility.State switch
        {
            MultiplayerCompatibilityState.Compatible => "Verified compatible",
            MultiplayerCompatibilityState.UnsupportedGameVersion => "Verified unsupported",
            MultiplayerCompatibilityState.ModNotInstalled => "Unknown (mod not installed)",
            MultiplayerCompatibilityState.ModFilesIncomplete => "Unknown (mod files incomplete)",
            MultiplayerCompatibilityState.ModReleaseUnverified => "Mod release unverified",
            _ => "Unknown"
        };

        var settingsExist = !string.IsNullOrWhiteSpace(mod.SettingsPath) && File.Exists(mod.SettingsPath);
        ModSettingsStatus = settingsExist
            ? "sekiro_coop_settings.ini present"
            : "Not created yet. Prepare a host or join session.";

        Me3Status = me3.Detail;

        var blockers = new List<string>();
        if (!game.IsCrackedInstall && !compatibility.CanLaunch)
        {
            blockers.Add(compatibility.Detail);
        }

        if (!game.IsCrackedInstall && !me3.IsTrusted)
        {
            blockers.Add(me3.Detail);
        }

        if (string.IsNullOrWhiteSpace(me3.Path))
        {
            blockers.Add(me3.Detail);
        }

        if (!settingsExist)
        {
            blockers.Add("No session configuration was found. Prepare a host or join session first.");
        }

        if (!game.IsCrackedInstall && !game.SteamRunning)
        {
            blockers.Add("Steam is not running. Start Steam for the modded launch.");
        }

        CanLaunchModded = blockers.Count == 0;
        ModLaunchBlockers = string.Join(" ", blockers);
        ModdedLaunchMessage = string.Empty;
    }

    private void ApplyModSettings(ModInstallation mod, ModSettingsSnapshot snapshot)
    {
        ModSettingsPath = snapshot.Path ?? mod.SettingsPath ?? "Not created yet";
        SettingsSourceNote = snapshot.FileExists
            ? "Values below were read from sekiro_coop_settings.ini; missing keys fall back to mod defaults."
            : "sekiro_coop_settings.ini does not exist yet; the values below are the mod's built-in defaults.";

        ModWarnings.Clear();
        foreach (var warning in snapshot.Warnings)
        {
            ModWarnings.Add(warning);
        }
    }

    private void RebuildSettingItems(ModSettingsSnapshot snapshot)
    {
        GameplaySettings.Clear();
        DisplaySettings.Clear();
        AdvancedSettings.Clear();

        foreach (var definition in ModSettingCatalog.All)
        {
            var value = snapshot.Values.TryGetValue(definition.Key, out var existing)
                ? existing
                : EffectiveDefault(definition);
            var item = new ModSettingItemViewModel(definition, value);
            switch (definition.Section.ToUpperInvariant())
            {
                case "GAMEPLAY":
                    GameplaySettings.Add(item);
                    break;
                case "DISPLAY":
                    DisplaySettings.Add(item);
                    break;
                default:
                    AdvancedSettings.Add(item);
                    break;
            }
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RunGuardedAsync(async () =>
        {
            await LoadAsync().ConfigureAwait(true);
            SetStatus("Installation, Steam, and multiplayer compatibility states refreshed.", StatusTone.Neutral);
        }, "Settings", "Refreshing installation and compatibility...");
    }

    [RelayCommand]
    private async Task BrowseGameFolderAsync()
    {
        var folder = _dialogs.PickFolder("Select the Sekiro installation folder", _settings.GameDirectory);
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            _settings.GameDirectory = folder;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            await LoadAsync().ConfigureAwait(true);
            SetStatus(
                _game is { InstallationStatus: GameInstallationStatus.ReadyToLaunch }
                    ? "Game executable detected and validated in the selected folder."
                    : _game?.InstallationStatusDetail ?? "No game executable was found.",
                _game is { InstallationStatus: GameInstallationStatus.ReadyToLaunch }
                    ? StatusTone.Success
                    : StatusTone.Error);
        }, "Settings", "Validating the selected game folder...");
    }

    [RelayCommand]
    private async Task DetectGameAsync()
    {
        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            _settings.GameDirectory = null;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            await LoadAsync().ConfigureAwait(true);
            SetStatus(
                _game is { InstallationStatus: GameInstallationStatus.ReadyToLaunch }
                    ? "Game executable detected and validated in a Steam library."
                    : _game?.InstallationStatusDetail ?? "No Sekiro installation was found.",
                _game is { InstallationStatus: GameInstallationStatus.ReadyToLaunch }
                    ? StatusTone.Success
                    : StatusTone.Warning);
        }, "Settings", "Searching Steam libraries for sekiro.exe...");
    }

    [RelayCommand]
    private void OpenSteamStore()
    {
        try
        {
            _shell.OpenUrl(AppConstants.SekiroSteamStoreUrl);
        }
        catch (Exception ex)
        {
            Logger.Warn("Settings", "Could not open the Steam store page.", ex);
            SetStatus("The Steam store page could not be opened in the default browser.", StatusTone.Warning);
        }
    }

    [RelayCommand]
    private void VerifySteamFiles()
    {
        try
        {
            _shell.OpenSteamValidate(AppConstants.SekiroSteamAppId);
            SetStatus("Steam was asked to verify Sekiro's files. Steam must be installed to handle this request.",
                StatusTone.Neutral);
        }
        catch (Exception ex)
        {
            Logger.Warn("Settings", "Could not request Steam file verification.", ex);
            SetStatus("Steam file verification could not be requested. Steam installation was not detected.",
                StatusTone.Warning);
        }
    }

    [RelayCommand]
    private void OpenGameFolder()
    {
        if (_game?.GameDirectory is { } directory && Directory.Exists(directory))
        {
            _shell.OpenFolder(directory);
        }
        else
        {
            SetStatus("No game folder is detected.", StatusTone.Warning);
        }
    }

    [RelayCommand]
    private async Task LaunchStandaloneAsync()
    {
        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            var game = await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            _game = game;
            var mod = _mod ?? await _modInstallation
                .InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
            var steam = await _steamIntegration.InspectAsync(game).ConfigureAwait(true);
            var compatibility = _compatibility.Evaluate(game, mod);
            var me3 = _launchService.ResolveMe3(_settings.Me3Path);

            await _dispatcher.InvokeAsync(() =>
            {
                ApplyInstallation(game);
                ApplySteam(steam, game);
                ApplyCompatibility(game, mod, compatibility, me3);
            }).ConfigureAwait(true);

            var result = await _standaloneLaunch.LaunchAsync(game).ConfigureAwait(true);
            StandaloneLaunchMessage = result.Message;
            SetStatus(result.Message, result.Status switch
            {
                LaunchStatus.GameProcessDetected => StatusTone.Success,
                LaunchStatus.CommandAccepted => StatusTone.Warning,
                LaunchStatus.Refused => StatusTone.Warning,
                _ => StatusTone.Error
            });
        }, "Settings", "Starting the game without the multiplayer mod...");
    }

    [RelayCommand]
    private async Task LaunchModdedAsync()
    {
        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            var game = await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            var mod = await _modInstallation
                .InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
            var steam = await _steamIntegration.InspectAsync(game).ConfigureAwait(true);
            var compatibility = _compatibility.Evaluate(game, mod);
            var me3 = _launchService.ResolveMe3(_settings.Me3Path);
            _game = game;
            _mod = mod;

            await _dispatcher.InvokeAsync(() =>
            {
                ApplyInstallation(game);
                ApplySteam(steam, game);
                ApplyCompatibility(game, mod, compatibility, me3);
            }).ConfigureAwait(true);

            if (!CanLaunchModded)
            {
                SetStatus(ModLaunchBlockers, StatusTone.Warning);
                return;
            }

            var result = await _launchService.LaunchAsync(mod, game, _settings).ConfigureAwait(true);
            ModdedLaunchMessage = result.Message;
            SetStatus(result.Message, result.Status switch
            {
                LaunchStatus.GameProcessDetected => StatusTone.Success,
                LaunchStatus.CommandAccepted => StatusTone.Warning,
                LaunchStatus.Refused => StatusTone.Warning,
                _ => StatusTone.Error
            });
        }, "Settings", "Launching Sekiro through Sekiro Co-op and me3...");
    }

    [RelayCommand]
    private async Task SaveGameplayAsync()
    {
        await RunGuardedAsync(async () =>
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var errors = new List<string>();
            foreach (var item in GameplaySettings.Concat(DisplaySettings).Concat(AdvancedSettings))
            {
                if (!item.TryGetValue(out var value, out var error))
                {
                    errors.Add(error ?? $"{item.Label} is invalid.");
                    continue;
                }

                values[item.Key] = value;
            }

            if (errors.Count > 0)
            {
                SetStatus(string.Join(" ", errors), StatusTone.Error);
                return;
            }

            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            var game = _game ?? await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            var mod = _mod ?? await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
            if (mod.Compatibility != ModCompatibility.Compatible)
            {
                SetStatus("Sekiro Co-op is not configured. Install or select it in Mod Manager first.",
                    StatusTone.Error);
                return;
            }

            _settings.GameplayOverrides = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            var result = await _modSettings.WriteGameplayAsync(mod, values).ConfigureAwait(true);
            if (!result.Success)
            {
                SetStatus(result.Error ?? "The mod settings could not be written.", StatusTone.Error);
                return;
            }

            _mod = await _modInstallation.InspectAsync(mod.RootPath, game).ConfigureAwait(true);
            SetStatus(
                $"Wrote {result.WrittenKeys.Count} gameplay/display setting(s) to sekiro_coop_settings.ini. " +
                "Sekiro Co-op re-reads the file about every 2 seconds for most keys.",
                StatusTone.Success);
        }, "Settings", "Writing gameplay settings...");
    }

    [RelayCommand]
    private void RestoreDefaults()
    {
        foreach (var item in GameplaySettings.Concat(DisplaySettings).Concat(AdvancedSettings))
        {
            item.ApplyValue(EffectiveDefault(item.Definition));
        }

        SetStatus("The form now shows the launcher's defaults. Choose Save to write them.", StatusTone.Neutral);
    }

    /// <summary>
    /// Default shown for a setting that has no value in the INI yet. Cracked installs see the
    /// launcher's pinned values (native_session off) instead of the mod's, so a blind Save cannot
    /// write a combination that ends the session on the other PC.
    /// </summary>
    private string EffectiveDefault(ModSettingDefinition definition) =>
        ModSettingCatalog.EffectiveDefault(definition, _game?.IsCrackedInstall == true);

    [RelayCommand]
    private async Task CreateBackupAsync()
    {
        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            var game = _game ?? await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            var mod = _mod ?? await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
            var entry = await _backups.CreateSettingsBackupAsync(_settings, mod).ConfigureAwait(true);
            await _dispatcher.InvokeAsync(() =>
            {
                Backups.Insert(0, entry);
                SelectedBackup = entry;
                BackupSummary = $"Created {entry.DisplayName} ({entry.SizeBytes / 1024.0:0.0} KB).";
            }).ConfigureAwait(true);
            SetStatus("Settings backup created. Store it privately: it can contain the mod password.",
                StatusTone.Success);
        }, "Settings", "Creating a settings backup...");
    }

    [RelayCommand]
    private async Task RestoreBackupAsync()
    {
        if (SelectedBackup is null)
        {
            SetStatus("Select a backup first.", StatusTone.Warning);
            return;
        }

        if (!_userDialogs.Confirm("Restore settings backup",
                $"Restore '{SelectedBackup.DisplayName}'? Current launcher settings and the mod INI are replaced; " +
                "the previous mod INI is kept with a .pre-restore suffix."))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            var result = await _backups.RestoreSettingsBackupAsync(SelectedBackup.FilePath).ConfigureAwait(true);
            _settings = result.Settings;
            await _dispatcher.InvokeAsync(() =>
            {
                BackupSummary = string.Join(" ", result.Notes);
            }).ConfigureAwait(true);
            await LoadAsync().ConfigureAwait(true);
            SetStatus(
                result.ModSettingsRestored
                    ? "Backup restored: launcher settings and the mod INI were replaced."
                    : "Backup restored: launcher settings imported; the mod INI was not replaced.",
                StatusTone.Success);
        }, "Settings", "Restoring the backup...");
    }

    [RelayCommand]
    private void OpenBackupFolder()
    {
        Directory.CreateDirectory(_paths.BackupDirectory);
        _shell.OpenFolder(_paths.BackupDirectory);
    }

    [RelayCommand]
    private void OpenModSettingsFile()
    {
        var path = _mod?.SettingsPath ?? ModSettingsPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            SetStatus("sekiro_coop_settings.ini does not exist yet. Prepare a host or join configuration first.",
                StatusTone.Warning);
            return;
        }

        _shell.OpenFile(path);
    }
}
