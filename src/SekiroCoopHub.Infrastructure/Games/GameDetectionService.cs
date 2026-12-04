using System.Text.RegularExpressions;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class GameDetectionService : IGameDetectionService
{
    private readonly IAppLogger _logger;
    private readonly IGameVersionDetector _versionDetector;
    private readonly IGameBuildVerifier _buildVerifier;

    private static readonly string[] CrackedMarkerFiles =
    {
        "steam_emu.ini",
        "codex64.dll",
        "steam_api64.dll",
        "sekiro_c.dll",
        "game_crack.dll"
    };

    public GameDetectionService(
        IAppLogger logger,
        IGameVersionDetector versionDetector,
        IGameBuildVerifier buildVerifier)
    {
        _logger = logger;
        _versionDetector = versionDetector;
        _buildVerifier = buildVerifier;
    }

    public Task<GameInstallation> DetectAsync(
        LauncherSettings settings,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(DetectCore(settings.GameDirectory, manualOnly: false));
    }

    public Task<GameInstallation> DetectInDirectoryAsync(
        string directory,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return Task.FromResult(new GameInstallation
            {
                Compatibility = GameCompatibility.NotFound,
                InstallationStatus = GameInstallationStatus.NotDetected,
                InstallationNote = "The selected game folder does not exist. Choose the folder that contains sekiro.exe.",
                Issues = new[]
                {
                    new GameIssue(
                        "directory-missing",
                        IssueSeverity.Error,
                        "The selected game folder does not exist.")
                }
            });
        }

        return Task.FromResult(DetectCore(directory, manualOnly: true));
    }

    private GameInstallation DetectCore(string? selectedDirectory, bool manualOnly)
    {
        var steamRoot = SteamLocator.FindSteamRoot();
        var libraries = SteamLocator.GetLibraries(steamRoot);
        var steamRunning = ProcessQuery.IsRunning("steam");
        var candidates = new List<string>();

        var selectedExists = !string.IsNullOrWhiteSpace(selectedDirectory) &&
                             Directory.Exists(selectedDirectory);
        if (selectedExists)
        {
            candidates.Add(selectedDirectory!);
            try
            {
                candidates.AddRange(Directory.EnumerateDirectories(selectedDirectory!)
                    .OrderBy(Directory.GetLastWriteTimeUtc)
                    .Reverse());
            }
            catch (Exception)
            {
                // Ignore an unreadable selected folder.
            }
        }

        if (!manualOnly)
        {
            foreach (var library in libraries)
            {
                if (!string.IsNullOrWhiteSpace(library.InstallDir))
                {
                    candidates.Add(Path.Combine(library.CommonPath, library.InstallDir!));
                }

                candidates.Add(Path.Combine(library.CommonPath, "Sekiro"));
                candidates.Add(Path.Combine(library.CommonPath, "Sekiro Shadows Die Twice"));
            }
        }

        var executableDirectories = candidates
            .Where(Directory.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(d => File.Exists(Path.Combine(d, "sekiro.exe")))
            .ToList();

        // A selected parent folder can also hold an unpacked patch (a loose sekiro.exe with no
        // Data*.bdt archives) next to the real install. Prefer the candidate that actually has
        // the game archives; a loose executable cannot boot and would fail at launch.
        var gameDir = executableDirectories
            .FirstOrDefault(GameExecutableValidator.HasGameDataArchives)
            ?? executableDirectories.FirstOrDefault();

        if (gameDir is null)
        {
            return DetectWithoutExecutable(
                selectedDirectory,
                selectedExists,
                manualOnly,
                candidates,
                libraries,
                steamRoot,
                steamRunning);
        }

        var exe = Path.Combine(gameDir, "sekiro.exe");
        var validation = GameExecutableValidator.Validate(exe);
        var version = _versionDetector.Inspect(exe);
        var manifestPath = FindManifestFor(gameDir, libraries);
        var manifestExists = manifestPath is not null && File.Exists(manifestPath);
        var buildId = manifestExists ? ReadBuildId(manifestPath!) : null;
        var issues = new List<GameIssue>();

        // Detect cracked installation early: Steam messages must not contradict the
        // "Steam not required" status shown for these builds.
        var isCracked = CrackedMarkerFiles.Any(name => File.Exists(Path.Combine(gameDir, name)));

        var build = validation.IsValid
            ? _buildVerifier.Verify(exe, buildId)
            : GameBuildEvidence.NotEvaluated;
        var compatibility = build.Trust switch
        {
            GameBuildTrust.VerifiedSupported => GameCompatibility.Supported,
            GameBuildTrust.VerifiedUnsupported => GameCompatibility.Unsupported,
            _ => GameCompatibility.Unknown
        };

        if (!validation.IsValid)
        {
            issues.Add(new GameIssue(
                "executable-invalid",
                IssueSeverity.Error,
                "Game executable detected, but it is not a valid Windows executable. It will not be launched."));
        }
        else
        {
            issues.Add(new GameIssue(
                build.Trust switch
                {
                    GameBuildTrust.VerifiedSupported => "build-supported",
                    GameBuildTrust.VerifiedUnsupported => "build-unsupported",
                    _ => "build-unknown"
                },
                build.Trust switch
                {
                    GameBuildTrust.VerifiedSupported => IssueSeverity.Info,
                    GameBuildTrust.VerifiedUnsupported => IssueSeverity.Error,
                    _ => IssueSeverity.Warning
                },
                build.Detail));
        }

        if (!version.IsKnown && validation.IsValid)
        {
            issues.Add(new GameIssue(
                "metadata-unreadable",
                IssueSeverity.Info,
                "Windows executable metadata could not be read. This does not affect standalone launch; " +
                "the actual game build is still evaluated from trusted build evidence."));
        }

        if (!manifestExists && compatibility != GameCompatibility.Unsupported && !isCracked)
        {
            issues.Add(new GameIssue(
                "manifest-missing",
                IssueSeverity.Warning,
                "Steam manifest not found. Standalone executable launch may still be available."));
        }

        if (!steamRunning && !isCracked)
        {
            issues.Add(new GameIssue(
                "steam-not-running",
                IssueSeverity.Info,
                "Steam is not running. The launcher and standalone launch still work; the multiplayer mod requires Steam."));
        }

        // Detect cracked installation (steam emulator / CODEX / ElAmigos / Par30Game)
        var leftovers = new[] { "dinput8.dll", "steam_api64.org", "cream_api.ini", "SekiroOnlineFont.ttf" }
            .Where(name => File.Exists(Path.Combine(gameDir, name)))
            .ToList();
        if (leftovers.Count > 0)
        {
            issues.Add(new GameIssue(
                "online-mod-leftovers",
                IssueSeverity.Warning,
                "Files from another online mod are present: " + string.Join(", ", leftovers) +
                ". Remove them and use Steam's 'Verify integrity of game files' before installing Sekiro Co-op."));
        }

        var installationStatus = validation.IsValid
            ? GameInstallationStatus.ReadyToLaunch
            : GameInstallationStatus.ExecutableInvalid;

        // For cracked installs, Steam is not the source of truth
        var isSteamInstall = manifestExists && !isCracked;

        _logger.Info(
            "GameDetect",
            $"Found sekiro.exe at {gameDir}; installation {installationStatus}; " +
            $"executable metadata {version.DisplayVersion ?? "unknown"}; Steam manifest {manifestExists}; " +
            $"cracked={isCracked}; game build trust {build.Trust}; compatibility {compatibility}.");

        return new GameInstallation
        {
            Compatibility = compatibility,
            InstallationStatus = installationStatus,
            InstallationNote = validation.IsValid ? null : validation.Message,
            GameDirectory = gameDir,
            ExecutablePath = exe,
            ExecutableExists = true,
            ExecutableValid = validation.IsValid,
            ExecutableValidationError = validation.IsValid ? null : validation.Message,
            DetectedVersion = version.DisplayVersion,
            ExecutableSizeBytes = TryReadSize(exe),
            VersionKnown = version.IsKnown,
            ExecutableFileVersion = version.FileVersion,
            ExecutableProductVersion = version.ProductVersion,
            VersionDetectionMethod = version.Method,
            VersionDetectionDetail = version.Detail,
            BuildTrust = build.Trust,
            GameBuildLabel = build.BuildLabel,
            GameBuildMethod = build.Method,
            GameBuildDetail = build.Detail,
            SteamBuildId = buildId,
            SteamManifestPath = manifestPath,
            SteamManifestFound = manifestExists && !isCracked,
            SteamRunning = steamRunning && !isCracked,
            IsSteamInstall = isSteamInstall,
            IsCrackedInstall = isCracked,
            SteamRoot = steamRoot,
            Issues = issues
        };
    }

    private GameInstallation DetectWithoutExecutable(
        string? selectedDirectory,
        bool selectedExists,
        bool manualOnly,
        IReadOnlyList<string> candidates,
        IReadOnlyList<SteamLibrary> libraries,
        string? steamRoot,
        bool steamRunning)
    {
        var autoCandidate = !manualOnly
            ? candidates.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).FirstOrDefault()
            : null;

        var gameDirectory = selectedExists ? selectedDirectory : autoCandidate;
        var manifestPath = gameDirectory is not null
            ? FindManifestFor(gameDirectory, libraries)
            : libraries.FirstOrDefault(library => library.ManifestExists)?.ManifestPath;
        var manifestExists = manifestPath is not null && File.Exists(manifestPath);
        var buildId = manifestExists ? ReadBuildId(manifestPath!) : null;

        var status = selectedExists
            ? GameInstallationStatus.ExecutableMissing
            : autoCandidate is not null
                ? GameInstallationStatus.InstallationDetected
                : GameInstallationStatus.NotDetected;

        var note = status switch
        {
            GameInstallationStatus.ExecutableMissing =>
                "The selected game folder exists, but sekiro.exe was not found. Choose the folder that contains sekiro.exe.",
            GameInstallationStatus.InstallationDetected =>
                "A Sekiro installation folder was found in a Steam library, but sekiro.exe is missing. The installation is incomplete.",
            _ => null
        };

        // Detect cracked installation
        var isCracked = gameDirectory is not null &&
            CrackedMarkerFiles.Any(name => File.Exists(Path.Combine(gameDirectory, name)));

        var issues = new List<GameIssue>
        {
            new("executable-not-found", IssueSeverity.Error, "Game executable not found.")
        };

        if (selectedExists)
        {
            try
            {
                if (Directory.EnumerateFiles(selectedDirectory!, "*.iso").Any())
                {
                    issues.Add(new GameIssue(
                        "iso-archive",
                        IssueSeverity.Info,
                        "The selected folder contains an ISO archive, not an installed game. Install Sekiro through Steam; " +
                        "the launcher does not mount or unpack game archives."));
                }
            }
            catch (Exception)
            {
                // The folder was already accepted as existing; an unreadable listing is not fatal.
            }
        }

        if (!isCracked && !steamRunning)
        {
            issues.Add(new GameIssue(
                "steam-not-running",
                IssueSeverity.Info,
                "Steam is not running. The launcher can still detect an executable in a chosen folder."));
        }

        if (selectedExists && !isCracked && !manifestExists)
        {
            issues.Add(new GameIssue(
                "manifest-missing",
                IssueSeverity.Warning,
                "Steam manifest not found. Standalone executable launch may still be available once sekiro.exe is located."));
        }

        _logger.Info("GameDetect", $"Sekiro executable not found. Installation status: {status}.");

        return new GameInstallation
        {
            Compatibility = GameCompatibility.NotFound,
            InstallationStatus = status,
            InstallationNote = note,
            GameDirectory = gameDirectory,
            ExecutablePath = gameDirectory is null ? null : Path.Combine(gameDirectory, "sekiro.exe"),
            ExecutableExists = false,
            ExecutableValid = false,
            VersionKnown = false,
            VersionDetectionMethod = GameVersionEvidence.None.Method,
            VersionDetectionDetail = GameVersionEvidence.None.Detail,
            BuildTrust = GameBuildTrust.Unknown,
            GameBuildMethod = GameBuildEvidence.NotEvaluated.Method,
            GameBuildDetail = GameBuildEvidence.NotEvaluated.Detail,
            SteamBuildId = buildId,
            SteamManifestPath = manifestPath,
            SteamManifestFound = isCracked ? false : manifestExists,
            SteamRunning = isCracked ? false : steamRunning,
            IsSteamInstall = !isCracked && manifestExists && gameDirectory is not null,
            IsCrackedInstall = isCracked,
            SteamRoot = steamRoot,
            Issues = issues
        };
    }

    private static string? FindManifestFor(string gameDir, IReadOnlyList<SteamLibrary> libraries)
    {
        foreach (var library in libraries)
        {
            if (gameDir.StartsWith(library.CommonPath, StringComparison.OrdinalIgnoreCase))
            {
                return library.ManifestPath;
            }
        }

        var current = new DirectoryInfo(gameDir);
        while (current is not null)
        {
            var candidate = Path.Combine(current.FullName, "appmanifest_814380.acf");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            if (string.Equals(current.Name, "common", StringComparison.OrdinalIgnoreCase))
            {
                var steamApps = current.Parent;
                if (steamApps is not null)
                {
                    var manifest = Path.Combine(steamApps.FullName, "appmanifest_814380.acf");
                    if (File.Exists(manifest))
                    {
                        return manifest;
                    }
                }
            }

            current = current.Parent;
        }

        return null;
    }

    private static long? TryReadSize(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? ReadBuildId(string manifestPath)
    {
        try
        {
            var text = File.ReadAllText(manifestPath);
            var match = Regex.Match(text, "\"buildid\"\\s+\"(?<id>[^\"]+)\"", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups["id"].Value : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
