using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Core.Abstractions;

public interface IAppLogger
{
    string LogDirectory { get; }
    string CurrentLogFile { get; }
    event EventHandler<LogEntry>? EntryWritten;

    void Log(AppLogLevel level, string category, string message, Exception? exception = null);
    void Debug(string category, string message);
    void Info(string category, string message);
    void Warn(string category, string message, Exception? exception = null);
    void Error(string category, string message, Exception? exception = null);
    IReadOnlyList<LogEntry> Snapshot(int maximum = 2000);
}

public interface IAppSettingsStore
{
    string SettingsFilePath { get; }
    Task<LauncherSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(LauncherSettings settings, CancellationToken cancellationToken = default);
    Task ResetAsync(CancellationToken cancellationToken = default);
    Task ExportProtectedCopyAsync(string destinationPath, CancellationToken cancellationToken = default);
    Task<LauncherSettings> ImportProtectedCopyAsync(string sourcePath, CancellationToken cancellationToken = default);
}

public interface IGameDetectionService
{
    Task<GameInstallation> DetectAsync(LauncherSettings settings, CancellationToken cancellationToken = default);
    Task<GameInstallation> DetectInDirectoryAsync(string directory, CancellationToken cancellationToken = default);
}

public interface IGameVersionDetector
{
    GameVersionEvidence Inspect(string? executablePath);
}

public interface IGameBuildVerifier
{
    GameBuildEvidence Verify(string? executablePath, string? steamBuildId);
}

public interface IGameBuildCatalogProvider
{
    GameBuildCatalogStatus Load();
}

public interface ISteamIntegrationService
{
    Task<SteamIntegration> InspectAsync(GameInstallation game, CancellationToken cancellationToken = default);
}

public interface IModCompatibilityService
{
    MultiplayerCompatibility Evaluate(GameInstallation game, ModInstallation mod);
}

public interface IModReleaseCatalogProvider
{
    ModReleaseCatalog? Load();
}

public interface IModReleaseVerifier
{
    ModReleaseEvidence Verify(string dllPath);
}

public interface IModPackageVerifier
{
    ModPackageEvidence VerifyArchive(string zipPath);
    ModPackageContentsEvidence VerifyContents(
        string dllPath,
        string packageRoot,
        string archiveRoot,
        ModPackageEvidence archive);
}

public interface IProcessStarter
{
    ProcessStartOutcome Start(ProcessStartRequest request);
}

public interface IGameProcessQuery
{
    IReadOnlyList<int> FindProcessIds(string processName);
    bool IsProcessRunning(int processId);
}

public interface IProcessRunner
{
    IManagedProcess Start(ProcessStartRequest request, bool redirectOutput);
}

public interface IManagedProcess : IDisposable
{
    int Id { get; }
    bool HasExited { get; }
    int ExitCode { get; }
    Task<string> ReadStandardOutputAsync(CancellationToken cancellationToken);
    Task<string> ReadStandardErrorAsync(CancellationToken cancellationToken);
}

public interface IMe3Locator
{
    Me3Resolution Resolve(string? configuredPath);
}

public interface IMe3CandidateProvider
{
    IReadOnlyList<Me3InstallLocation> Discover();
}

public interface IStandaloneGameLaunchService
{
    LaunchValidation Validate(GameInstallation game);
    Task<LaunchResult> LaunchAsync(GameInstallation game, CancellationToken cancellationToken = default);
}

public interface IModInstallationService
{
    Task<ModInstallation> InspectAsync(
        string? modRoot,
        GameInstallation game,
        CancellationToken cancellationToken = default);

    Task<ModInstallation> InstallFromZipAsync(string zipPath, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InstalledModVersion>> ListInstalledAsync(CancellationToken cancellationToken = default);
    Task<string> EnsureLauncherProfileAsync(ModInstallation mod, CancellationToken cancellationToken = default);
}

public interface IModSettingsService
{
    Task<ModSettingsSnapshot> ReadAsync(ModInstallation mod, CancellationToken cancellationToken = default);
    Task<ModWriteResult> WriteHostAsync(ModInstallation mod, LauncherSettings settings, bool crackedInstall = false, CancellationToken cancellationToken = default);
    Task<ModWriteResult> WriteJoinAsync(ModInstallation mod, LauncherSettings settings, bool crackedInstall = false, CancellationToken cancellationToken = default);
    Task<ModWriteResult> WriteGameplayAsync(ModInstallation mod, IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default);
}

public interface IModProfileService
{
    ModProfile CreateFromCurrent(LauncherSettings settings, string name);
    Task ApplyAsync(LauncherSettings settings, ModProfile profile, ModInstallation mod, bool crackedInstall = false, CancellationToken cancellationToken = default);
}

public interface INetworkAdapterService
{
    Task<IReadOnlyList<NetworkAdapterInfo>> GetAdaptersAsync(CancellationToken cancellationToken = default);
    NetworkAdapterInfo? PickPreferred(IReadOnlyList<NetworkAdapterInfo> adapters, string? preferredId, bool preferZeroTier);
}

public interface IUdpDiagnosticsService
{
    Task<UdpDiagnosticResult> TestLocalBindingAsync(int port, string? bindAddress, CancellationToken cancellationToken = default);
    Task<UdpDiagnosticResult> ProbeAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken = default);
}

public interface IZeroTierService
{
    Task<ZeroTierStatus> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Brings ZeroTier online when that is possible without guessing: starts the
    /// service (with a UAC prompt when needed) or opens the ZeroTier window so the
    /// user can join a network.
    /// </summary>
    Task<ZeroTierActionResult> ConnectAsync(CancellationToken cancellationToken = default);

    Task<ZeroTierActionResult> OpenControlPanelAsync();
}

public interface IZeroTierPresenceService
{
    bool IsRunning { get; }
    int Port { get; }

    /// <summary>Binds the presence channel and starts announcing/listening.</summary>
    Task<PresenceSnapshot> StartAsync(PresenceSelfState self, CancellationToken cancellationToken = default);

    Task<PresenceSnapshot> StopAsync();

    /// <summary>Replaces what this launcher advertises; safe to call from the UI thread.</summary>
    void UpdateSelf(PresenceSelfState self);

    /// <summary>Peer table with expired entries removed. Never blocks.</summary>
    PresenceSnapshot GetSnapshot();
}

public interface IFirewallService
{
    /// <summary>
    /// Ensures an inbound UDP rule exists for the launcher presence port (28110)
    /// and the mod game port (28100). Creates it with one Windows elevation prompt
    /// when missing; never throws when the user declines.
    /// </summary>
    Task<FirewallRuleResult> EnsureCoopRulesAsync(CancellationToken cancellationToken = default);
}

public interface IBundledModBootstrapService
{
    /// <summary>
    /// Copies the Sekiro Co-op package that ships next to the launcher into the
    /// user's mod folder when it is missing or is not the known 1.0.11-beta build.
    /// Never overwrites the user's settings file, and keeps a backup of any
    /// different DLL it replaces. Returns the installed folder, or null when the
    /// launcher package has no bundled mod.
    /// </summary>
    Task<string?> EnsureBundledModAsync(string? configuredRoot, CancellationToken cancellationToken = default);
}

public interface ICrackedBuildCompatibilityService
{
    CrackedModPatchStatus Inspect(string? dllPath);
    Task<CrackedModPatchStatus> ApplyAsync(string dllPath, CancellationToken cancellationToken = default);
    Task<CrackedModPatchStatus> RestoreAsync(string dllPath, CancellationToken cancellationToken = default);
}

public interface ISessionMonitor
{
    Task<SessionSnapshot> GetSnapshotAsync(ModInstallation mod, CancellationToken cancellationToken = default);
}

public interface IBackupService
{
    Task<BackupEntry> CreateSettingsBackupAsync(LauncherSettings settings, ModInstallation mod, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BackupEntry>> ListBackupsAsync(CancellationToken cancellationToken = default);
    Task<BackupRestoreResult> RestoreSettingsBackupAsync(string backupPath, CancellationToken cancellationToken = default);}

public interface IShellService
{
    void OpenFolder(string path);
    void OpenUrl(string url);
    void OpenFile(string path);
    void OpenSteamApp(string appId);
    void OpenSteamValidate(string appId);
}

public interface IModdedGameLaunchService
{
    LaunchValidation Validate(ModInstallation mod, GameInstallation game, LauncherSettings settings);

    Task<LaunchResult> LaunchAsync(
        ModInstallation mod,
        GameInstallation game,
        LauncherSettings settings,
        CancellationToken cancellationToken = default);

    Me3Resolution ResolveMe3(string? configuredPath);
}

public interface IGameLaunchService : IModdedGameLaunchService
{
}

public interface IUserDialogService
{
    bool Confirm(string title, string message);
    void ShowInfo(string title, string message);
}

public interface IFileDialogService
{
    string? PickFolder(string title, string? initialDirectory = null);
    string? PickOpenFile(string title, string filter, string? initialDirectory = null);
    string? PickSaveFile(string title, string filter, string defaultFileName);
}

public interface IClipboardService
{
    void SetText(string text);
    string? GetText();
}

public interface IUiDispatcher
{
    bool IsUiThread { get; }
    Task InvokeAsync(Action action);
}

public interface INavigationService
{
    void Navigate(string pageKey);
}

public interface INavigationAware
{
    Task OnNavigatedToAsync();
    Task OnNavigatedFromAsync();
}
