using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

public sealed partial class ModManagerViewModel : PageViewModel
{
    private readonly IAppSettingsStore _settingsStore;
    private readonly IGameDetectionService _gameDetection;
    private readonly IModInstallationService _modInstallation;
    private readonly IModProfileService _profileService;
    private readonly IGameLaunchService _launchService;
    private readonly IFileDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly IUserDialogService _userDialogs;
    private readonly IUiDispatcher _dispatcher;
    private readonly INavigationService _navigation;
    private LauncherSettings _settings = new();
    private GameInstallation? _game;
    private ModInstallation? _mod;
    private bool _loading;

    public ModManagerViewModel(
        IAppSettingsStore settingsStore,
        IGameDetectionService gameDetection,
        IModInstallationService modInstallation,
        IModProfileService profileService,
        IGameLaunchService launchService,
        IFileDialogService dialogs,
        IShellService shell,
        IUserDialogService userDialogs,
        IUiDispatcher dispatcher,
        INavigationService navigation,
        IAppLogger logger) : base(logger)
    {
        _settingsStore = settingsStore;
        _gameDetection = gameDetection;
        _modInstallation = modInstallation;
        _profileService = profileService;
        _launchService = launchService;
        _dialogs = dialogs;
        _shell = shell;
        _userDialogs = userDialogs;
        _dispatcher = dispatcher;
        _navigation = navigation;
    }

    public override string PageKey => "mods";
    public override string NavLabel => "Mod Manager";
    public override string NavHint => "Install & verify";
    public override string NavWatermark => "MODS";
    public override string NavGlyph => "\uE74C";
    public override string NavDescription => "Install and verify Sekiro Co-op";
    public override string Title => "Mod Manager";
    public override string Subtitle => "Sekiro Co-op is installed outside the game folder and loaded with me3.";

    public ObservableCollection<string> Issues { get; } = new();
    public ObservableCollection<ModProfile> Profiles { get; } = new();
    public ObservableCollection<InstalledModVersion> InstalledVersions { get; } = new();

    [ObservableProperty] private string modVersion = "unknown";
    [ObservableProperty] private string modStatus = "Not inspected";
    [ObservableProperty] private StatusTone modTone = StatusTone.Neutral;
    [ObservableProperty] private string modRoot = string.Empty;
    [ObservableProperty] private string dllPath = "Not found";
    [ObservableProperty] private string settingsPath = "Not created yet";
    [ObservableProperty] private string profilePath = "Not generated";
    [ObservableProperty] private string licensePath = "Not found";
    [ObservableProperty] private bool settingsFileExists;
    [ObservableProperty] private bool profileExists;
    [ObservableProperty] private string gameStatus = "Not checked";
    [ObservableProperty] private StatusTone gameTone = StatusTone.Neutral;
    [ObservableProperty] private string me3Path = "Not found";
    [ObservableProperty] private bool me3Found;
    [ObservableProperty] private string me3Note = "me3 has not been checked yet.";
    [ObservableProperty] private bool canAdoptMe3;
    private string? _discoveredMe3Path;
    [ObservableProperty] private ModProfile? selectedProfile;
    [ObservableProperty] private string newProfileName = "My co-op profile";
    [ObservableProperty] private string profileNameEdit = string.Empty;
    [ObservableProperty] private string profileDescriptionEdit = string.Empty;
    [ObservableProperty] private string installSummary = string.Empty;
    [ObservableProperty] private string dllVerification = "Not checked";
    [ObservableProperty] private string releaseVerification = "Not checked";
    [ObservableProperty] private string gameBuildVerification = "Not checked";
    [ObservableProperty] private string releaseProvenance = "No install provenance recorded.";
    [ObservableProperty] private string dllSha256 = "not available";
    [ObservableProperty] private string archiveSha256 = "Not recorded";
    [ObservableProperty] private string archiveVerification = "Not checked";
    [ObservableProperty] private string installRecord = "No install manifest.";
    [ObservableProperty] private InstalledModVersion? selectedInstalledVersion;
    [ObservableProperty] private string versionsSummary = "No installed versions were found in the launcher mods folder.";

    public string InstallNote =>
        "Install the official release ZIP here. The launcher hashes the archive and the DLL, verifies the pinned " +
        "official release and its license files, installs into its own mods folder, and records the hashes, " +
        "provenance and install time. It generates a separate me3 profile, leaving the official sekiro-coop.me3 " +
        "untouched. Nothing is written into the game folder.";

    public string GameRequirementNote =>
        "Sekiro Co-op targets the Steam version of Sekiro 1.06. A Steam manifest entry and sekiro.exe file " +
        "version are display-only evidence: the modded launch stays blocked until a trusted verifier confirms the installed game build.";

    public string SupportedGameVersion => AppConstants.SupportedGameVersion;

    public string SupportedPlayersNote =>
        "The mod accepts 2-6 players. Two players is the well-tested path; the mod author reports that 3+ " +
        "player parties are unit-tested only and were never live-tested. This launcher renders four party slots " +
        "and does not claim that four-player connectivity has been verified; a fifth or sixth player only " +
        "appears in the mod's in-game overlay.";

    public string ProfileNote =>
        "Profiles store the password, player name, transport, host address, UDP port and gameplay overrides. " +
        "Applying a profile writes only keys verified in Sekiro Co-op's own settings parser.";

    public override async Task OnNavigatedToAsync()
    {
        await RunGuardedAsync(LoadAsync, "Mods", "Inspecting the mod installation...");
    }

    public override Task OnNavigatedFromAsync() => Task.CompletedTask;

    private async Task LoadAsync()
    {
        _loading = true;
        _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
        var game = await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
        var mod = await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
        var me3 = _launchService.ResolveMe3(_settings.Me3Path);
        var installed = await _modInstallation.ListInstalledAsync().ConfigureAwait(true);
        _game = game;
        _mod = mod;

        await _dispatcher.InvokeAsync(() =>
        {
            ApplyModState(mod);
            ApplyGameState(game);
            InstalledVersions.Clear();
            foreach (var version in installed)
            {
                InstalledVersions.Add(version);
            }

            SelectedInstalledVersion = installed.FirstOrDefault(v =>
                                        string.Equals(v.RootPath, mod.RootPath, StringComparison.OrdinalIgnoreCase))
                                    ?? installed.FirstOrDefault();
            VersionsSummary = installed.Count == 0
                ? "No installed versions were found in the launcher mods folder."
                : $"{installed.Count} install(s) kept in the launcher mods folder. The active folder is selected.";
            Me3Found = me3.IsTrusted;
            Me3Path = me3.Path ?? "Not found";
            Me3Note = me3.Detail;
            _discoveredMe3Path = me3.RequiresConfirmation ? me3.Path : null;
            CanAdoptMe3 = me3.RequiresConfirmation && me3.Path is not null;

            Profiles.Clear();
            foreach (var profile in _settings.Profiles.OrderByDescending(p => p.UpdatedUtc))
            {
                Profiles.Add(profile);
            }

            SelectedProfile = Profiles.FirstOrDefault(p =>
                                  string.Equals(p.Id.ToString("D"), _settings.ActiveProfileId,
                                      StringComparison.OrdinalIgnoreCase))
                              ?? Profiles.FirstOrDefault();
            _loading = false;
        }).ConfigureAwait(true);
    }

    private void ApplyModState(ModInstallation mod)
    {
        ModStatus = mod.StatusTitle;
        ModTone = mod.Compatibility switch
        {
            ModCompatibility.Compatible when mod.GameCompatibilityVerified => StatusTone.Success,
            ModCompatibility.Compatible => StatusTone.Warning,
            ModCompatibility.Incomplete => StatusTone.Warning,
            ModCompatibility.Unverified => StatusTone.Warning,
            ModCompatibility.Unsupported => StatusTone.Error,
            _ => StatusTone.Warning
        };
        ModVersion = mod.DisplayVersion;
        ModRoot = mod.RootPath ?? "Not configured";
        DllPath = mod.DllPath ?? "Not found";
        SettingsPath = mod.SettingsPath ?? "Not created yet";
        SettingsFileExists = mod.SettingsFileExists;
        ProfilePath = mod.Me3ProfilePath ?? "Not generated";
        ProfileExists = mod.Me3ProfileExists;
        LicensePath = mod.LicensePath ?? "Not found";
        DllVerification = !mod.DllDetected
            ? "No sekiro_coop.dll was detected."
            : mod.DllStructurallyValid
                ? "DLL detected; PE/DLL structure valid."
                : $"DLL detected but not usable: {mod.DllValidationDetail}";
        ReleaseVerification = mod.VersionVerified
            ? $"DLL hash verified as {mod.DisplayVersion} ({mod.ReleaseVerificationMethod}). " +
              $"Build {mod.ReleaseBuildString ?? "unknown"}; signature {mod.ReleaseSignatureStatus ?? "unknown"}."
            : $"Release not verified. {mod.ReleaseVerificationDetail}";
        ReleaseProvenance = mod.ReleaseProvenance ??
                            "No trusted release provenance is recorded for this folder.";
        DllSha256 = mod.DllSha256 ?? "not available";
        ArchiveSha256 = mod.ArchiveSha256 ??
                        "Not recorded (manual folder selection or an install without a manifest).";
        ArchiveVerification = mod.ArchiveVerified
            ? "The install manifest records that the ZIP archive hash matched a pinned release at install time."
            : "The ZIP archive hash was not verified for this folder.";
        InstallRecord = mod.InstalledUtc is { } installedUtc
            ? $"Installed {installedUtc.ToLocalTime():g} by Sekiro Co-op Zero."
            : "No launcher install manifest was found; the install time is unknown.";
        GameBuildVerification = mod.GameCompatibilityVerified
            ? "Installed game build is verified compatible."
            : "Game build is not verified compatible; the modded launch stays blocked.";
        Issues.Clear();
        foreach (var issue in mod.Issues)
        {
            Issues.Add($"{issue.Severity}: {issue.Message}");
        }
    }

    private void ApplyGameState(GameInstallation game)
    {
        GameStatus = $"{game.StatusTitle} - {game.StatusDetail}";
        GameTone = game.Compatibility switch
        {
            GameCompatibility.Supported => StatusTone.Success,
            GameCompatibility.Unsupported => StatusTone.Error,
            GameCompatibility.Unknown => StatusTone.Warning,
            _ => StatusTone.Warning
        };
    }

    partial void OnSelectedProfileChanged(ModProfile? value)
    {
        if (_loading || value is null)
        {
            return;
        }

        ProfileNameEdit = value.Name;
        ProfileDescriptionEdit = value.Description;
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RunGuardedAsync(LoadAsync, "Mods", "Refreshing mod state...");
    }

    [RelayCommand]
    private async Task BrowseModFolderAsync()
    {
        var folder = _dialogs.PickFolder("Select the folder that contains sekiro_coop.dll", _settings.ModRootPath);
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            var game = await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            var mod = await _modInstallation.InspectAsync(folder, game).ConfigureAwait(true);
            _mod = mod;
            await ApplyAndSaveModAsync(mod).ConfigureAwait(true);
        }, "Mods", "Inspecting the selected folder...");
    }

    [RelayCommand]
    private async Task InstallZipAsync()
    {
        var zip = _dialogs.PickOpenFile(
            "Select the official Sekiro Co-op release ZIP",
            "Sekiro Co-op release (*.zip)|*.zip|All files (*.*)|*.*",
            _settings.ModRootPath);
        if (string.IsNullOrWhiteSpace(zip))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            var installed = await _modInstallation.InstallFromZipAsync(zip).ConfigureAwait(true);
            _mod = installed;
            if (installed.RootPath is not null && installed.Compatibility != ModCompatibility.Incomplete)
            {
                InstallSummary =
                    $"Copied Sekiro Co-op {installed.DisplayVersion} into {installed.RootPath}.";
                await ApplyAndSaveModAsync(installed).ConfigureAwait(true);
                await LoadAsync().ConfigureAwait(true);
            }
            else
            {
                // A rejected package must not hide the install that is still active.
                var rejection = installed.Issues.Count > 0
                    ? installed.Issues[0].Message
                    : installed.StatusDetail;
                InstallSummary = rejection;
                await LoadAsync().ConfigureAwait(true);
                SetStatus(rejection, StatusTone.Error);
            }
        }, "Mods", "Installing the mod ZIP...");
    }

    private async Task ApplyAndSaveModAsync(ModInstallation mod)
    {
        if (mod.Compatibility != ModCompatibility.Incomplete && mod.RootPath is not null)
        {
            _settings.ModRootPath = mod.RootPath;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
        }

        await _dispatcher.InvokeAsync(() => ApplyModState(mod)).ConfigureAwait(true);
        var fullyCompatible = mod.Compatibility == ModCompatibility.Compatible &&
                              mod.GameCompatibilityVerified;
        SetStatus(
            fullyCompatible
                ? $"Mod folder accepted: {mod.StatusTitle}."
                : mod.StatusDetail,
            fullyCompatible ? StatusTone.Success : StatusTone.Warning);
    }

    [RelayCommand]
    private async Task UseInstalledVersionAsync()
    {
        var selected = SelectedInstalledVersion;
        if (selected is null)
        {
            SetStatus("Select an installed version first.", StatusTone.Warning);
            return;
        }

        if (string.Equals(selected.RootPath, _mod?.RootPath, StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("That version is already the active mod folder.", StatusTone.Neutral);
            return;
        }

        if (!_userDialogs.Confirm(
                "Switch mod version",
                $"Make '{selected.VersionLabel}' the active Sekiro Co-op install?\n\n" +
                $"{selected.RootPath}\n\n" +
                "The launcher only changes its selected folder. No installed files are deleted."))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            var game = await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            var mod = await _modInstallation.InspectAsync(selected.RootPath, game).ConfigureAwait(true);
            if (mod.Compatibility == ModCompatibility.Incomplete || mod.RootPath is null)
            {
                SetStatus(mod.StatusDetail, StatusTone.Error);
                return;
            }

            _settings.ModRootPath = mod.RootPath;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            await LoadAsync().ConfigureAwait(true);
            SetStatus(
                $"Active mod folder switched to {mod.StatusTitle}. Previous installs were kept.",
                mod.Compatibility == ModCompatibility.Compatible ? StatusTone.Success : StatusTone.Warning);
        }, "Mods", "Switching the active mod version...");
    }

    [RelayCommand]
    private void OpenModSettings() => _navigation.Navigate("settings");

    [RelayCommand]
    private void OpenBackups() => _navigation.Navigate("settings");

    [RelayCommand]
    private async Task GenerateProfileAsync()
    {
        await RunGuardedAsync(async () =>
        {
            var game = _game ?? await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            var mod = _mod ?? await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
            if (mod.DllPath is null || !mod.DllStructurallyValid)
            {
                SetStatus("Select a folder that contains a structurally valid sekiro_coop.dll first.", StatusTone.Error);
                return;
            }

            var profile = await _modInstallation.EnsureLauncherProfileAsync(mod).ConfigureAwait(true);
            var refreshed = await _modInstallation.InspectAsync(mod.RootPath, game).ConfigureAwait(true);
            _mod = refreshed;
            await _dispatcher.InvokeAsync(() => ApplyModState(refreshed)).ConfigureAwait(true);
            SetStatus($"me3 profile written: {Path.GetFileName(profile)}.", StatusTone.Success);
        }, "Mods", "Writing the me3 profile...");
    }

    [RelayCommand]
    private async Task BrowseMe3Async()
    {
        var path = _dialogs.PickOpenFile(
            "Select me3.exe", "me3 executable (me3.exe)|me3.exe|Executables (*.exe)|*.exe", null);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            var resolution = _launchService.ResolveMe3(path);
            if (!resolution.IsTrusted)
            {
                Me3Note = resolution.Detail;
                _discoveredMe3Path = resolution.RequiresConfirmation ? resolution.Path : null;
                CanAdoptMe3 = resolution.RequiresConfirmation && resolution.Path is not null;
                SetStatus(resolution.Detail, StatusTone.Error);
                return;
            }

            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            _settings.Me3Path = resolution.Path;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            Me3Path = resolution.Path!;
            Me3Found = true;
            Me3Note = resolution.Detail;
            _discoveredMe3Path = null;
            CanAdoptMe3 = false;
            SetStatus("me3 path saved and validated.", StatusTone.Success);
        }, "Mods", "Saving the me3 path...");
    }

    [RelayCommand]
    private async Task AdoptMe3Async()
    {
        var path = _discoveredMe3Path;
        if (!CanAdoptMe3 || string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (!_userDialogs.Confirm(
                "Trust this me3 executable",
                $"Use this executable for modded launches?\n\n{path}\n\n" +
                "Only confirm if you installed me3 from the official release page."))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            var resolution = _launchService.ResolveMe3(path);
            if (!resolution.IsTrusted)
            {
                SetStatus(resolution.Detail, StatusTone.Error);
                return;
            }

            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            _settings.Me3Path = resolution.Path;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            Me3Path = resolution.Path!;
            Me3Found = true;
            Me3Note = resolution.Detail;
            _discoveredMe3Path = null;
            CanAdoptMe3 = false;
            SetStatus("me3 path saved and validated.", StatusTone.Success);
        }, "Mods", "Saving the me3 path...");
    }

    [RelayCommand]
    private async Task CreateProfileAsync()
    {
        await RunGuardedAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(NewProfileName))
            {
                SetStatus("Enter a profile name.", StatusTone.Error);
                return;
            }

            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            var profile = _profileService.CreateFromCurrent(_settings, NewProfileName);
            _settings.Profiles.Add(profile);
            _settings.ActiveProfileId = profile.Id.ToString("D");
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);

            await _dispatcher.InvokeAsync(() =>
            {
                Profiles.Insert(0, profile);
                SelectedProfile = profile;
            }).ConfigureAwait(true);
            SetStatus($"Profile '{profile.Name}' created from the current settings.", StatusTone.Success);
        }, "Mods", "Creating the profile...");
    }

    [RelayCommand]
    private async Task ApplyProfileAsync()
    {
        if (SelectedProfile is null)
        {
            SetStatus("Select a profile first.", StatusTone.Warning);
            return;
        }

        await RunGuardedAsync(async () =>
        {
            var game = _game ?? await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            var mod = _mod ?? await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
            if (mod.DllPath is null || !mod.DllStructurallyValid)
            {
                SetStatus("A folder with a structurally valid Sekiro Co-op DLL is required before applying a profile.",
                    StatusTone.Error);
                return;
            }

            await _profileService.ApplyAsync(_settings, SelectedProfile, mod, game.IsCrackedInstall).ConfigureAwait(true);
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            await _dispatcher.InvokeAsync(() => SelectedProfile = SelectedProfile).ConfigureAwait(true);
            SetStatus(
                $"Profile '{SelectedProfile.Name}' applied. Its connection values were written to sekiro_coop_settings.ini.",
                StatusTone.Success);
        }, "Mods", "Applying the profile...");
    }

    [RelayCommand]
    private async Task SaveProfileDetailsAsync()
    {
        if (SelectedProfile is null)
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            var stored = _settings.Profiles.FirstOrDefault(p => p.Id == SelectedProfile.Id);
            if (stored is null)
            {
                SetStatus("The selected profile no longer exists.", StatusTone.Warning);
                return;
            }

            stored.Name = string.IsNullOrWhiteSpace(ProfileNameEdit) ? stored.Name : ProfileNameEdit.Trim();
            stored.Description = ProfileDescriptionEdit.Trim();
            stored.UpdatedUtc = DateTimeOffset.UtcNow;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);

            await _dispatcher.InvokeAsync(() =>
            {
                var index = Profiles.IndexOf(SelectedProfile);
                if (index >= 0)
                {
                    Profiles[index] = stored;
                    SelectedProfile = stored;
                }
            }).ConfigureAwait(true);
            SetStatus("Profile details saved.", StatusTone.Success);
        }, "Mods", "Saving profile details...");
    }

    [RelayCommand]
    private async Task DeleteProfileAsync()
    {
        if (SelectedProfile is null)
        {
            return;
        }

        if (!_userDialogs.Confirm("Delete profile",
                $"Delete the profile '{SelectedProfile.Name}'? The mod settings file is not changed."))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            _settings.Profiles.RemoveAll(p => p.Id == SelectedProfile.Id);
            if (string.Equals(_settings.ActiveProfileId, SelectedProfile.Id.ToString("D"),
                    StringComparison.OrdinalIgnoreCase))
            {
                _settings.ActiveProfileId = null;
            }

            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            await _dispatcher.InvokeAsync(() =>
            {
                Profiles.Remove(SelectedProfile);
                SelectedProfile = Profiles.FirstOrDefault();
            }).ConfigureAwait(true);
            SetStatus("Profile deleted.", StatusTone.Success);
        }, "Mods", "Deleting the profile...");
    }

    [RelayCommand]
    private void OpenModFolder()
    {
        var path = _mod?.RootPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            SetStatus("No mod folder is configured.", StatusTone.Warning);
            return;
        }

        _shell.OpenFolder(path);
    }

    [RelayCommand]
    private void OpenSettingsFile()
    {
        var path = _mod?.SettingsPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            SetStatus("sekiro_coop_settings.ini does not exist yet. Prepare a session or launch the mod once.",
                StatusTone.Warning);
            return;
        }

        _shell.OpenFile(path);
    }

    [RelayCommand]
    private void OpenMe3Folder()
    {
        if (string.IsNullOrWhiteSpace(Me3Path) || Me3Path == "Not found")
        {
            SetStatus("me3 was not found.", StatusTone.Warning);
            return;
        }

        var directory = Path.GetDirectoryName(Me3Path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            _shell.OpenFolder(directory);
        }
    }

    [RelayCommand]
    private void OpenLicense()
    {
        if (_mod?.LicensePath is { } license && File.Exists(license))
        {
            _shell.OpenFile(license);
        }
        else
        {
            SetStatus("LICENSE.txt was not found in the mod folder.", StatusTone.Warning);
        }
    }

    [RelayCommand]
    private void OpenModReleases() => _shell.OpenUrl(AppConstants.ModReleasesUrl);

    [RelayCommand]
    private void OpenModDocumentation() => _shell.OpenUrl(AppConstants.ModReadmeUrl);

    [RelayCommand]
    private void OpenMe3Releases() => _shell.OpenUrl(AppConstants.Me3ReleasesUrl);

    [RelayCommand]
    private void OpenModLog()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sekiro-coop", "log.txt");
        if (File.Exists(path))
        {
            _shell.OpenFile(path);
        }
        else
        {
            SetStatus("Sekiro Co-op's log does not exist yet.", StatusTone.Warning);
        }
    }
}
