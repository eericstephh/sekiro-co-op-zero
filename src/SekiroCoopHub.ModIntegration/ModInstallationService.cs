using System.Diagnostics;
using System.Text.Json;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.ModIntegration;

public sealed class ModInstallationService : IModInstallationService
{
    private static readonly JsonSerializerOptions ManifestJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly AppPaths _paths;
    private readonly IAppLogger _logger;
    private readonly IModReleaseVerifier _releaseVerifier;
    private readonly IModPackageVerifier _packageVerifier;

    public ModInstallationService(
        AppPaths paths,
        IAppLogger logger,
        IModReleaseVerifier releaseVerifier,
        IModPackageVerifier packageVerifier)
    {
        _paths = paths;
        _logger = logger;
        _releaseVerifier = releaseVerifier;
        _packageVerifier = packageVerifier;
    }

    public Task<ModInstallation> InspectAsync(
        string? modRoot,
        GameInstallation game,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = ResolveRoot(modRoot);
        return Task.FromResult(Inspect(root, game));
    }

    public Task<ModInstallation> InstallFromZipAsync(string zipPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
        {
            throw new FileNotFoundException("The selected mod ZIP was not found.", zipPath);
        }

        var info = new FileInfo(zipPath);
        if (info.Length > 200L * 1024 * 1024)
        {
            throw new InvalidDataException("The selected ZIP is larger than the 200 MB limit.");
        }

        var archiveEvidence = _packageVerifier.VerifyArchive(zipPath);
        Directory.CreateDirectory(_paths.ModsDirectory);
        var token = Guid.NewGuid().ToString("N");
        var staging = Path.Combine(_paths.ModsDirectory, ".installing-" + token);
        var assembly = Path.Combine(_paths.ModsDirectory, ".assembling-" + token);
        var destination = (string?)null;
        try
        {
            SafeZipExtractor.ExtractToDirectory(zipPath, staging);
            var dlls = Directory
                .EnumerateFiles(staging, AppConstants.ModDllName, SearchOption.AllDirectories)
                .Where(p => string.Equals(Path.GetFileName(p), AppConstants.ModDllName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Count(c => c == Path.DirectorySeparatorChar))
                .ToList();

            if (dlls.Count == 0)
            {
                return Task.FromResult(new ModInstallation
                {
                    Compatibility = ModCompatibility.Incomplete,
                    RootPath = null,
                    Issues = new[]
                    {
                        new ModIssue("zip-no-dll", IssueSeverity.Error,
                            $"The ZIP does not contain {AppConstants.ModDllName}. Use the official Sekiro Co-op release ZIP.")
                    }
                });
            }

            if (dlls.Count > 1)
            {
                var names = string.Join(", ",
                    dlls.Select(p => Path.GetRelativePath(staging, p)).Take(6));
                _logger.Warn("ModInstall", $"Rejected a ZIP with {dlls.Count} copies of {AppConstants.ModDllName}: {names}");
                return Task.FromResult(new ModInstallation
                {
                    Compatibility = ModCompatibility.Incomplete,
                    RootPath = null,
                    Issues = new[]
                    {
                        new ModIssue("zip-ambiguous-dll", IssueSeverity.Error,
                            $"The ZIP contains {dlls.Count} copies of {AppConstants.ModDllName} ({names}). " +
                            "The launcher refuses to guess which package to install; use the official release ZIP.")
                    }
                });
            }

            var dll = dlls[0];
            var packageRoot = Path.GetDirectoryName(dll)!;
            var contents = _packageVerifier.VerifyContents(dll, packageRoot, staging, archiveEvidence);
            if (!contents.CanInstall)
            {
                var issues = contents.Issues ?? Array.Empty<ModIssue>();
                _logger.Warn("ModInstall", $"Rejected the ZIP package: {contents.Detail}");
                return Task.FromResult(new ModInstallation
                {
                    Compatibility = ModCompatibility.Incomplete,
                    RootPath = null,
                    Issues = issues
                });
            }

            var files = CollectInstallFiles(staging, packageRoot);
            var duplicate = files
                .GroupBy(f => f.Relative, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(g => g.Count() > 1);
            if (duplicate is not null)
            {
                return Task.FromResult(new ModInstallation
                {
                    Compatibility = ModCompatibility.Incomplete,
                    RootPath = null,
                    Issues = new[]
                    {
                        new ModIssue("zip-ambiguous-layout", IssueSeverity.Error,
                            $"The ZIP contains conflicting files named '{duplicate.Key}' in more than one package location. " +
                            "The launcher refuses to merge an ambiguous layout.")
                    }
                });
            }

            Directory.CreateDirectory(assembly);
            foreach (var (source, relative) in files)
            {
                var target = Path.GetFullPath(Path.Combine(assembly, relative));
                if (!IsUnder(assembly, target))
                {
                    throw new InvalidDataException($"The archive entry escapes the installation folder: '{relative}'.");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(source, target);
            }

            var version = contents.DllVersion ?? ReadVersion(Path.Combine(assembly, AppConstants.ModDllName));
            var manifest = new ModInstallManifest
            {
                Version = version ?? "unknown",
                DllSha256 = contents.DllSha256 ?? ArtifactHasher.Sha256File(Path.Combine(assembly, AppConstants.ModDllName)),
                ArchiveSha256 = archiveEvidence.Sha256,
                Provenance = contents.Release?.Provenance ??
                             "User-provided ZIP; no trusted release entry matched this package.",
                BuildString = contents.Release?.BuildString,
                SignatureStatus = contents.Release?.SignatureStatus,
                Source = contents.Release?.Source ?? "User-provided ZIP",
                ArchiveVerified = archiveEvidence.IsTrustedArchive,
                ReleaseVerified = contents.IsTrusted,
                InstalledUtc = DateTimeOffset.UtcNow
            };
            var manifestPath = Path.Combine(assembly, AppConstants.ModInstallManifestFileName);
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, ManifestJson));

            var folderName = "sekiro-coop-" + Sanitize(version ?? DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            destination = Path.Combine(_paths.ModsDirectory, folderName);
            var counter = 2;
            while (Directory.Exists(destination))
            {
                destination = Path.Combine(_paths.ModsDirectory, $"{folderName}-{counter++}");
            }

            Directory.Move(assembly, destination);
            _logger.Info("ModInstall",
                $"Installed Sekiro Co-op {version ?? "(version unknown)"} from ZIP into {destination} " +
                $"({files.Count} file(s), package root '{Path.GetFileName(packageRoot)}', " +
                $"archive verified={archiveEvidence.IsTrustedArchive}, release verified={contents.IsTrusted}).");
            return Task.FromResult(Inspect(destination, game: null));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _logger.Error("ModInstall", "Mod ZIP installation failed.", ex);
            if (destination is not null && Directory.Exists(destination))
            {
                try
                {
                    Directory.Delete(destination, recursive: true);
                }
                catch (Exception cleanupEx)
                {
                    _logger.Warn("ModInstall", $"Could not roll back partial install '{destination}'.", cleanupEx);
                }
            }

            throw new InvalidOperationException($"Could not install the mod ZIP: {ex.Message}", ex);
        }
        finally
        {
            DeleteTemporaryDirectory(staging, "staging");
            DeleteTemporaryDirectory(assembly, "assembly");
        }
    }

    private static readonly string[] RequiredRootFiles =
    {
        "LICENSE.txt",
        "LICENSE",
        "COPYING",
        "COPYING.txt",
        "NOTICE",
        "NOTICE.txt",
        "README.md",
        "README.txt",
        AppConstants.ModSettingsFileName,
        AppConstants.ModProfileFileName,
        "sekiro-coop.me3"
    };

    private static readonly string[] RequiredRootDirectories = { "licenses", "licences" };

    private static List<(string Source, string Relative)> CollectInstallFiles(
        string staging,
        string packageRoot)
    {
        var files = new List<(string Source, string Relative)>();
        foreach (var file in Directory.EnumerateFiles(packageRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(packageRoot, file);
            if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                throw new InvalidDataException($"The package contains a file outside its folder: '{relative}'.");
            }

            files.Add((file, relative));
        }

        // Release Zips often wrap the DLL folder and keep the license/settings at the ZIP root.
        var current = packageRoot;
        while (!SamePath(current, staging))
        {
            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent))
            {
                break;
            }

            current = parent;
            foreach (var file in Directory.EnumerateFiles(current, "*", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(file);
                if (!IsRequiredRootFile(name))
                {
                    continue;
                }

                if (!IsUnder(staging, file))
                {
                    continue;
                }

                if (files.Any(f => string.Equals(f.Relative, name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                files.Add((file, name));
            }

            foreach (var directory in Directory.EnumerateDirectories(current, "*", SearchOption.TopDirectoryOnly))
            {
                var directoryName = Path.GetFileName(directory);
                if (!RequiredRootDirectories.Any(required =>
                        string.Equals(required, directoryName, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.Combine(
                        directoryName,
                        Path.GetRelativePath(directory, file));
                    if (files.Any(f => string.Equals(f.Relative, relative, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    files.Add((file, relative));
                }
            }
        }

        return files;
    }

    private static bool IsRequiredRootFile(string name) =>
        RequiredRootFiles.Any(required => string.Equals(required, name, StringComparison.OrdinalIgnoreCase));

    private static bool IsUnder(string root, string path)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) +
                             Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);

    private void DeleteTemporaryDirectory(string path, string label)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("ModInstall", $"Could not remove {label} folder '{path}'.", ex);
        }
    }

    public Task<IReadOnlyList<InstalledModVersion>> ListInstalledAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var installed = new List<InstalledModVersion>();
        if (!Directory.Exists(_paths.ModsDirectory))
        {
            return Task.FromResult<IReadOnlyList<InstalledModVersion>>(installed);
        }

        foreach (var directory in Directory.EnumerateDirectories(_paths.ModsDirectory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Path.GetFileName(directory).StartsWith('.'))
            {
                continue;
            }

            var dllPath = Path.Combine(directory, AppConstants.ModDllName);
            if (!File.Exists(dllPath))
            {
                continue;
            }

            var release = _releaseVerifier.Verify(dllPath);
            if (string.IsNullOrWhiteSpace(release.Sha256))
            {
                continue;
            }

            var manifest = ReadManifest(directory);
            var installedUtc = manifest?.InstalledUtc ??
                               new DateTimeOffset(File.GetLastWriteTimeUtc(directory), TimeSpan.Zero);
            installed.Add(new InstalledModVersion(
                directory,
                release.IsVerified
                    ? release.VerifiedVersion!
                    : manifest?.Version ?? ReadVersion(dllPath) ?? "unknown",
                release.Sha256!,
                manifest?.ArchiveSha256,
                release.Release?.Provenance ??
                (release.IsVerified
                    ? manifest?.Provenance ?? "No provenance record."
                    : "No trusted release provenance; the local install manifest is informational only."),
                installedUtc,
                release.IsVerified,
                manifest is not null));
        }

        return Task.FromResult<IReadOnlyList<InstalledModVersion>>(
            installed
                .OrderByDescending(v => v.InstalledUtc)
                .ThenBy(v => v.FolderName, StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    public async Task<string> EnsureLauncherProfileAsync(
        ModInstallation mod,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mod.RootPath) || string.IsNullOrWhiteSpace(mod.DllPath) ||
            !File.Exists(mod.DllPath))
        {
            throw new InvalidOperationException("A valid sekiro_coop.dll is required before a profile can be created.");
        }

        var profilePath = Path.Combine(mod.RootPath, AppConstants.ModProfileFileName);
        var content =
            "profileVersion = \"v1\"\n" +
            "# Generated by Sekiro Co-op Zero. The official sekiro-coop.me3 is not modified.\n" +
            "# Co-op uses its own save file; the normal Sekiro save is not touched.\n" +
            "savefile = \"S0000.coop.sl2\"\n\n" +
            "[[supports]]\n" +
            "game = \"sekiro\"\n\n" +
            "[[natives]]\n" +
            $"path = \"{AppConstants.ModDllName}\"\n" +
            "optional = false\n" +
            "enabled = true\n";

        var existing = File.Exists(profilePath) ? await File.ReadAllTextAsync(profilePath, cancellationToken) : null;
        if (!string.Equals(existing, content, StringComparison.Ordinal))
        {
            var temp = profilePath + ".tmp-" + Guid.NewGuid().ToString("N");
            await File.WriteAllTextAsync(temp, content, cancellationToken).ConfigureAwait(false);
            File.Move(temp, profilePath, overwrite: true);
            _logger.Info("ModProfile", $"Wrote me3 profile '{profilePath}'.");
        }

        return profilePath;
    }

    private string? ResolveRoot(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
        {
            if (File.Exists(Path.Combine(configured, AppConstants.ModDllName)))
            {
                return configured;
            }

            // The user may have selected a parent folder containing one or more installs.
            var child = Directory.EnumerateDirectories(configured)
                .Where(d => File.Exists(Path.Combine(d, AppConstants.ModDllName)))
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (child is not null)
            {
                return child;
            }

            return configured;
        }

        var defaultRoot = Path.Combine(_paths.ModsDirectory, "sekiro-coop");
        if (File.Exists(Path.Combine(defaultRoot, AppConstants.ModDllName)))
        {
            return defaultRoot;
        }

        if (Directory.Exists(_paths.ModsDirectory))
        {
            return Directory.EnumerateDirectories(_paths.ModsDirectory)
                .Where(d => File.Exists(Path.Combine(d, AppConstants.ModDllName)))
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }

        return null;
    }

    private ModInstallation Inspect(string? root, GameInstallation? game)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            return new ModInstallation
            {
                Compatibility = ModCompatibility.NotFound,
                Issues = new[]
                {
                    new ModIssue("mod-not-configured", IssueSeverity.Info,
                        "No Sekiro Co-op folder is configured. Choose the folder containing sekiro_coop.dll or install the official release ZIP.")
                }
            };
        }

        var dllPath = Path.Combine(root, AppConstants.ModDllName);
        var settingsPath = Path.Combine(root, AppConstants.ModSettingsFileName);
        var officialProfile = Path.Combine(root, "sekiro-coop.me3");
        var launcherProfile = Path.Combine(root, AppConstants.ModProfileFileName);
        var license = Path.Combine(root, "LICENSE.txt");
        var issues = new List<ModIssue>();

        if (!File.Exists(dllPath))
        {
            return new ModInstallation
            {
                Compatibility = ModCompatibility.Incomplete,
                RootPath = root,
                SettingsPath = settingsPath,
                DllDetected = false,
                DllStructurallyValid = false,
                DllValidationDetail = $"{AppConstants.ModDllName} was not found in this folder.",
                Issues = new[]
                {
                    new ModIssue("dll-missing", IssueSeverity.Error,
                        $"{AppConstants.ModDllName} was not found in this folder.")
                }
            };
        }

        var dllCheck = ModDllValidator.Validate(dllPath);
        if (!dllCheck.IsValid)
        {
            issues.Add(new ModIssue("dll-invalid", IssueSeverity.Error, dllCheck.Message));
            return new ModInstallation
            {
                Compatibility = ModCompatibility.Incomplete,
                RootPath = root,
                DllPath = dllPath,
                SettingsPath = settingsPath,
                LicensePath = File.Exists(license) ? license : null,
                SettingsFileExists = File.Exists(settingsPath),
                DllDetected = true,
                DllStructurallyValid = false,
                DllValidationDetail = dllCheck.Message,
                ReleaseVerificationDetail =
                    "The DLL cannot be verified as a Sekiro Co-op release because its file structure is invalid.",
                Issues = issues
            };
        }

        var metadataVersion = ReadVersion(dllPath);
        var versionIdentified = !string.IsNullOrWhiteSpace(metadataVersion);
        var release = _releaseVerifier.Verify(dllPath);
        var manifest = ReadManifest(root);
        var version = release.IsVerified ? release.VerifiedVersion : metadataVersion;

        if (!release.IsVerified)
        {
            issues.Add(new ModIssue("release-unverified", IssueSeverity.Warning,
                release.Detail + " Modded launch stays blocked until a trusted release entry verifies this DLL."));
        }

        if (!versionIdentified && !release.IsVerified)
        {
            issues.Add(new ModIssue("version-unknown", IssueSeverity.Warning,
                "The mod DLL has no readable version metadata and no trusted release entry matches it. " +
                "Players must still use the exact same build."));
        }
        else if (release.Release is { RequiredFiles.Count: > 0 } trusted &&
                 FindMissingNoticeFiles(root, trusted).Count > 0)
        {
            issues.Add(new ModIssue("notices-missing", IssueSeverity.Warning,
                "This folder contains the trusted Sekiro Co-op DLL but is missing some upstream license or " +
                "notice files. Reinstall the official release ZIP to preserve them."));
        }
        else if (versionIdentified && !string.Equals(metadataVersion, AppConstants.OfficialModVersion,
                     StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new ModIssue("version-differs", IssueSeverity.Info,
                $"This build reports {metadataVersion}. The launcher's settings catalog was verified against the " +
                $"public {AppConstants.SourceSchemaVersion} source and the official {AppConstants.OfficialModVersion} " +
                "embedded settings template. It only writes documented keys, but other builds may add options."));
        }

        if (!File.Exists(settingsPath))
        {
            issues.Add(new ModIssue("ini-missing", IssueSeverity.Info,
                "sekiro_coop_settings.ini is not present yet. The launcher will create a minimal, verified settings file when you prepare a session."));
        }

        if (!File.Exists(officialProfile) && !File.Exists(launcherProfile))
        {
            issues.Add(new ModIssue("profile-missing", IssueSeverity.Info,
                "No me3 profile is present. The launcher can generate one that points at this DLL."));
        }

        if (game is { Compatibility: not GameCompatibility.Supported, IsCrackedInstall: false })
        {
            issues.Add(new ModIssue("game-build-unverified", IssueSeverity.Warning,
                "Sekiro Co-op requires a verified compatible game build. The installed game build is not verified as compatible " +
                "(it may be unknown or verified as unsupported)."));
        }

        if (game?.GameDirectory is { } gameDir)
        {
            var leftovers = new[]
                {
                    "dinput8.dll", "steam_api64.org", "cream_api.ini", "SekiroOnlineFont.ttf"
                }
                .Where(name => File.Exists(Path.Combine(gameDir, name)))
                .ToList();
            if (leftovers.Count > 0)
            {
                issues.Add(new ModIssue("online-mod-leftovers", IssueSeverity.Warning,
                    "Files from another online mod were found in the game folder: " + string.Join(", ", leftovers) +
                    ". Sekiro Co-op's guide asks you to remove them and verify the Steam files."));
            }
        }

        var state = File.Exists(settingsPath) ? "settings present" : "settings not generated yet";
        _logger.Info(
            "ModInspect",
            $"Inspected {root}: version {version ?? "unknown"}, release verified={release.IsVerified}, {state}.");

        var licensePath = FindLicense(root);
        return new ModInstallation
        {
            Compatibility = release.IsVerified ? ModCompatibility.Compatible : ModCompatibility.Unverified,
            RootPath = root,
            DllPath = dllPath,
            SettingsPath = settingsPath,
            Me3ProfilePath = File.Exists(launcherProfile) ? launcherProfile : File.Exists(officialProfile) ? officialProfile : null,
            Me3ProfileExists = File.Exists(launcherProfile) || File.Exists(officialProfile),
            LicensePath = licensePath,
            Version = version,
            SettingsFileExists = File.Exists(settingsPath),
            DllDetected = true,
            DllStructurallyValid = true,
            VersionIdentified = versionIdentified,
            VersionVerified = release.IsVerified,
            GameCompatibilityVerified = game?.Compatibility == GameCompatibility.Supported,
            DllValidationDetail = dllCheck.Message,
            ReleaseVerificationMethod = release.Method,
            ReleaseVerificationDetail = release.Detail,
            DllSha256 = release.Sha256,
            ArchiveSha256 = manifest?.ArchiveSha256,
            ReleaseProvenance = release.Release?.Provenance ??
                                (release.IsVerified
                                    ? manifest?.Provenance
                                    : manifest?.Provenance is { } recorded
                                        ? $"Unverified package; local install record: {recorded}"
                                        : null),
            ReleaseBuildString = release.Release?.BuildString ?? manifest?.BuildString,
            ReleaseSignatureStatus = release.Release?.SignatureStatus ?? manifest?.SignatureStatus,
            InstalledUtc = manifest?.InstalledUtc,
            ArchiveVerified = manifest?.ArchiveVerified ?? false,
            Issues = issues
        };
    }

    private static ModInstallManifest? ReadManifest(string root)
    {
        var path = Path.Combine(root, AppConstants.ModInstallManifestFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ModInstallManifest>(File.ReadAllText(path), ManifestJson);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static List<string> FindMissingNoticeFiles(string root, ModReleaseEntry release)
    {
        var missing = new List<string>();
        foreach (var file in release.RequiredFiles ?? Array.Empty<ModReleaseFile>())
        {
            var candidate = Path.Combine(root, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(candidate))
            {
                missing.Add(file.RelativePath);
                continue;
            }

            try
            {
                if (!string.Equals(
                        ArtifactHasher.Sha256File(candidate),
                        file.Sha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    missing.Add(file.RelativePath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                missing.Add(file.RelativePath);
            }
        }

        return missing;
    }

    private static string? FindLicense(string root)
    {
        foreach (var name in new[] { "LICENSE.txt", "LICENSE", "COPYING", "NOTICE", "NOTICE.txt" })
        {
            var candidate = Path.Combine(root, name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? ReadVersion(string dllPath)
    {
        try
        {
            var version = FileVersionInfo.GetVersionInfo(dllPath);
            return string.IsNullOrWhiteSpace(version.FileVersion) ? version.ProductVersion : version.FileVersion;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Sanitize(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Select(c => invalid.Contains(c) ? '-' : c).ToArray();
        return new string(chars).Trim('-', ' ');
    }
}
