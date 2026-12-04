namespace SekiroCoopHub.Core.Models;

public enum GameCompatibility
{
    NotFound,
    Unsupported,
    Unknown,
    Supported
}

public enum GameInstallationStatus
{
    NotDetected,
    InstallationDetected,
    ExecutableMissing,
    ExecutableInvalid,
    ReadyToLaunch
}

public enum IssueSeverity
{
    Info,
    Warning,
    Error
}

public sealed record GameIssue(string Code, IssueSeverity Severity, string Message);

public sealed record GameVersionEvidence(
    string? FileVersion,
    string? ProductVersion,
    string? DisplayVersion,
    bool IsKnown,
    string Method,
    string Detail)
{
    public static GameVersionEvidence None { get; } = new(
        null,
        null,
        null,
        false,
        "Windows executable metadata (FileVersionInfo)",
        "No Windows executable metadata could be read. This does not affect standalone launch; the actual game build is unknown.");
}

public enum GameBuildTrust
{
    Unknown,
    VerifiedSupported,
    VerifiedUnsupported
}

public sealed record GameBuildEvidence(
    GameBuildTrust Trust,
    string? BuildLabel,
    string Method,
    string Detail)
{
    public static GameBuildEvidence Unknown { get; } = new(
        GameBuildTrust.Unknown,
        null,
        "No trusted build fingerprint",
        "The actual Sekiro game build could not be established from reliable, independently verified evidence. " +
        "Windows executable metadata is not proof of the installed build.");

    public static GameBuildEvidence NotEvaluated { get; } = new(
        GameBuildTrust.Unknown,
        null,
        "Not evaluated",
        "The executable is not valid, so the game build was not evaluated.");

    public static GameBuildEvidence UnknownFromManifest(string buildId) => new(
        GameBuildTrust.Unknown,
        null,
        "Steam manifest buildid (unmapped)",
        $"Steam reports buildid {buildId}, but this launcher has no trusted mapping from build id to game version. " +
        "The actual game build remains unknown.");

    public static GameBuildEvidence VerifiedSupported(string buildLabel, string method, string detail) =>
        new(GameBuildTrust.VerifiedSupported, buildLabel, method, detail);

    public static GameBuildEvidence VerifiedUnsupported(string buildLabel, string method, string detail) =>
        new(GameBuildTrust.VerifiedUnsupported, buildLabel, method, detail);
}

public sealed class GameInstallation
{
    public GameCompatibility Compatibility { get; init; } = GameCompatibility.NotFound;
    public GameInstallationStatus InstallationStatus { get; init; } = GameInstallationStatus.NotDetected;
    public string? InstallationNote { get; init; }
    public string? GameDirectory { get; init; }
    public string? ExecutablePath { get; init; }
    public bool ExecutableExists { get; init; }
    public bool ExecutableValid { get; init; }
    public string? ExecutableValidationError { get; init; }
    public string? DetectedVersion { get; init; }
    public long? ExecutableSizeBytes { get; init; }
    public bool VersionKnown { get; init; }
    public string? ExecutableFileVersion { get; init; }
    public string? ExecutableProductVersion { get; init; }
    public string? VersionDetectionMethod { get; init; }
    public string? VersionDetectionDetail { get; init; }
    public GameBuildTrust BuildTrust { get; init; }
    public string? GameBuildLabel { get; init; }
    public string? GameBuildMethod { get; init; }
    public string? GameBuildDetail { get; init; }
    public string? SteamBuildId { get; init; }
    public string? SteamManifestPath { get; init; }
    public bool SteamManifestFound { get; init; }
    public bool SteamRunning { get; init; }
    public bool IsSteamInstall { get; init; }
    public bool IsCrackedInstall { get; init; }
    public string? SteamRoot { get; init; }
    public IReadOnlyList<GameIssue> Issues { get; init; } = Array.Empty<GameIssue>();
    public DateTimeOffset CheckedUtc { get; init; } = DateTimeOffset.UtcNow;

    public bool HasLaunchableExecutable => InstallationStatus == GameInstallationStatus.ReadyToLaunch;

    public string InstallationStatusTitle => InstallationStatus switch
    {
        GameInstallationStatus.ReadyToLaunch => "Detected",
        GameInstallationStatus.ExecutableInvalid => "Executable invalid",
        GameInstallationStatus.ExecutableMissing => "Executable missing",
        GameInstallationStatus.InstallationDetected => "Installation detected",
        _ => "Not detected"
    };

    public string InstallationStatusDetail => InstallationNote ?? InstallationStatus switch
    {
        GameInstallationStatus.ReadyToLaunch =>
            "sekiro.exe was found and validated as a Windows executable. Standalone launch is available. " +
            "The actual game build and multiplayer compatibility are evaluated separately below.",
        GameInstallationStatus.ExecutableInvalid =>
            "sekiro.exe was found, but it is not a valid Windows executable and will not be launched.",
        GameInstallationStatus.ExecutableMissing =>
            "The game folder exists, but sekiro.exe was not found there. Choose the folder that contains sekiro.exe.",
        GameInstallationStatus.InstallationDetected =>
            "A Sekiro installation folder was found, but sekiro.exe is missing. The installation is incomplete.",
        _ => "No Sekiro installation was found in the selected folder or in the Steam libraries."
    };

    public string ExecutableStatusDisplay => InstallationStatus switch
    {
        GameInstallationStatus.ReadyToLaunch => "Valid",
        GameInstallationStatus.ExecutableInvalid => "Invalid",
        _ => "Not found"
    };

    public string StandaloneLaunchDisplay => HasLaunchableExecutable ? "Available" : "Unavailable";

    public string VersionDisplay => VersionKnown
        ? DetectedVersion ?? ExecutableFileVersion ?? ExecutableProductVersion ?? "unknown"
        : "unknown";

    public string ExecutableMetadataDisplay => VersionKnown ? VersionDisplay : "Not available";

    public string GameBuildDisplay => BuildTrust == GameBuildTrust.Unknown
        ? "Unknown"
        : GameBuildLabel ?? "Verified (label unavailable)";

    public string CompatibilityDisplay => Compatibility switch
    {
        GameCompatibility.Supported => "Verified compatible",
        GameCompatibility.Unsupported => "Verified unsupported",
        GameCompatibility.Unknown => "Unknown",
        _ => "Not evaluated"
    };

    public string StatusTitle => Compatibility switch
    {
        GameCompatibility.Supported => "Multiplayer compatibility verified",
        GameCompatibility.Unknown => "Multiplayer compatibility unknown",
        GameCompatibility.Unsupported => "Multiplayer compatibility unsupported",
        _ => "Game executable not found"
    };

    public string StatusDetail => Compatibility switch
    {
        GameCompatibility.Supported =>
            "A trusted verifier confirmed that the installed game build is supported by Sekiro Co-op. " +
            "Steam running state is not part of this compatibility decision.",
        GameCompatibility.Unknown =>
            "The executable is valid, but the actual game build could not be verified. " +
            "Standalone launch is available; multiplayer compatibility is unknown.",
        GameCompatibility.Unsupported =>
            "A trusted verifier confirmed that the installed game build is not supported by Sekiro Co-op. " +
            "Standalone launch may still be available.",
        _ => "No valid sekiro.exe was found. Choose the game folder in Game Settings."
    };
}

public sealed class SteamIntegration
{
    public bool SteamInstalled { get; init; }
    public bool SteamRunning { get; init; }
    public bool ManifestFound { get; init; }
    public string? SteamRoot { get; init; }
    public string? ManifestPath { get; init; }
    public string? BuildId { get; init; }

    public string InstallationLabel => SteamInstalled
        ? "Steam installation detected"
        : "Steam installation not detected";

    public string ProcessLabel => SteamRunning
        ? "Steam is running"
        : "Steam is not running";

    public string ManifestLabel => ManifestFound
        ? "Sekiro manifest found"
        : "Sekiro manifest not found";

    public string BuildLabel => string.IsNullOrWhiteSpace(BuildId) ? "unknown" : BuildId!;

    public string Summary => ManifestFound
        ? "Steam integration is informational and does not control the launcher."
        : "Steam manifest not found. Standalone executable launch may still be available.";

    public string IndependenceNote =>
        "The launcher opens and can start the game executable whether Steam is running or not. " +
        "Sekiro Co-op itself needs Steam and the Steam build of Sekiro.";
}

public enum MultiplayerCompatibilityState
{
    Compatible,
    UnsupportedGameVersion,
    ModNotInstalled,
    ModFilesIncomplete,
    ModReleaseUnverified,
    CompatibilityUnknown
}

public sealed class MultiplayerCompatibility
{
    public MultiplayerCompatibilityState State { get; init; } = MultiplayerCompatibilityState.CompatibilityUnknown;
    public string Title { get; init; } = "Compatibility unknown";
    public string Detail { get; init; } = string.Empty;
    public IReadOnlyList<string> Blockers { get; init; } = Array.Empty<string>();

    public bool CanLaunch => State == MultiplayerCompatibilityState.Compatible;
}
