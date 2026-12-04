using System.Diagnostics;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class ModPackageVerifier : IModPackageVerifier
{
    private static readonly string[] LicenseNames =
    {
        "LICENSE.txt", "LICENSE", "COPYING", "COPYING.txt", "NOTICE", "NOTICE.txt"
    };

    private readonly IModReleaseCatalogProvider _catalogProvider;
    private readonly IAppLogger _logger;

    public ModPackageVerifier(IModReleaseCatalogProvider catalogProvider, IAppLogger logger)
    {
        _catalogProvider = catalogProvider;
        _logger = logger;
    }

    public ModPackageEvidence VerifyArchive(string zipPath)
    {
        var sha256 = ArtifactHasher.Sha256File(zipPath);
        var match = LoadTrustedEntries()
            .FirstOrDefault(e => ModReleaseVerifier.IsSha256(e.ArchiveSha256) &&
                                 string.Equals(e.ArchiveSha256!.Trim(), sha256, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            _logger.Info("ModPackage",
                "The selected ZIP does not match a pinned release archive. Its DLL and notices are checked separately.");
            return new ModPackageEvidence(
                false,
                sha256,
                "The selected ZIP does not match a pinned release archive. " +
                "Its contents are checked separately and the install stays unverified.");
        }

        _logger.Info("ModPackage", $"The selected ZIP matches the pinned archive hash for {match.Version}.");
        return new ModPackageEvidence(
            true,
            sha256,
            $"The ZIP matches the pinned archive SHA-256 for the official {match.Version} release.",
            match);
    }

    public ModPackageContentsEvidence VerifyContents(
        string dllPath,
        string packageRoot,
        string archiveRoot,
        ModPackageEvidence archive)
    {
        var dllSha256 = ArtifactHasher.Sha256File(dllPath);
        var dllSize = new FileInfo(dllPath).Length;
        var version = ReadVersion(dllPath);
        var unexpected = FindUnexpectedDlls(archiveRoot, dllPath);
        if (unexpected.Count > 0)
        {
            return ModPackageContentsEvidence.Rejected(
                $"The package contains unexpected DLL file(s): {string.Join(", ", unexpected)}. " +
                "The launcher installs only a package with a single sekiro_coop.dll.",
                dllSha256);
        }

        var trustedEntries = LoadTrustedEntries();
        var release = archive.Release;
        if (release is not null &&
            !string.Equals(release.Sha256.Trim(), dllSha256, StringComparison.OrdinalIgnoreCase))
        {
            return ModPackageContentsEvidence.Rejected(
                $"The ZIP matches the pinned archive hash for {release.Version}, but the extracted " +
                $"sekiro_coop.dll SHA-256 is {dllSha256}, not {release.Sha256}. The archive may have been altered.",
                dllSha256);
        }

        release ??= trustedEntries.FirstOrDefault(e =>
            string.Equals(e.Sha256.Trim(), dllSha256, StringComparison.OrdinalIgnoreCase) &&
            (e.DllSize is null || e.DllSize == dllSize));

        var unexpectedExecutables = FindUnexpectedExecutables(archiveRoot, release);
        if (unexpectedExecutables.Count > 0)
        {
            return ModPackageContentsEvidence.Rejected(
                $"The package contains unexpected executable file(s): {string.Join(", ", unexpectedExecutables)}. " +
                "The launcher preserves only the pinned upstream helper and never runs bundled executables.",
                dllSha256);
        }

        if (release is not null)
        {
            if (release.DllSize is { } expectedSize && expectedSize != dllSize)
            {
                return ModPackageContentsEvidence.Rejected(
                    $"sekiro_coop.dll matches the trusted release hash but its size is {dllSize} bytes " +
                    $"instead of {expectedSize}. The launcher refuses this package.",
                    dllSha256);
            }

            var missing = FindMissingRequiredFiles(packageRoot, archiveRoot, release);
            if (missing.Count > 0)
            {
                return ModPackageContentsEvidence.Rejected(
                    $"sekiro_coop.dll matches the trusted {release.Version} release, but required license or " +
                    $"notice files are missing or altered: {string.Join(", ", missing)}. " +
                    "The launcher refuses to install a package that drops its licenses.",
                    dllSha256);
            }

            _logger.Info("ModPackage",
                $"sekiro_coop.dll and the release notices match the trusted {release.Version} release.");
            return new ModPackageContentsEvidence(
                true,
                true,
                dllSha256,
                version ?? release.Version,
                $"sekiro_coop.dll matches the pinned {release.Version} release and the required " +
                "license and notice files are intact.",
                release);
        }

        if (!HasLicenseText(packageRoot, archiveRoot))
        {
            return ModPackageContentsEvidence.Rejected(
                "The package does not contain a LICENSE or NOTICE file. The launcher preserves upstream " +
                "licenses, so it refuses an install that drops them.",
                dllSha256);
        }

        _logger.Warn("ModPackage",
            $"The package is not a trusted release (archive {archive.Sha256}, DLL {dllSha256}). It will install as unverified.");
        var detail =
            "Neither the ZIP archive nor sekiro_coop.dll matches a pinned official release. " +
            "The package is installed so you can inspect it, but modded launch stays blocked until " +
            "the DLL matches a trusted release entry.";
        return new ModPackageContentsEvidence(
            false,
            false,
            dllSha256,
            version,
            detail,
            null,
            new[]
            {
                new ModIssue("release-unverified", IssueSeverity.Warning,
                    "This package is not a trusted Sekiro Co-op release. Multiplayer compatibility is not claimed.")
            });
    }

    private List<ModReleaseEntry> LoadTrustedEntries()
    {
        try
        {
            var catalog = _catalogProvider.Load();
            return catalog?.Releases
                .Where(e => ModReleaseVerifier.IsSha256(e.Sha256) && !string.IsNullOrWhiteSpace(e.Version))
                .ToList() ?? new List<ModReleaseEntry>();
        }
        catch (Exception ex)
        {
            _logger.Error("ModPackage", "The trusted release catalog could not be loaded.", ex);
            return new List<ModReleaseEntry>();
        }
    }

    private static List<string> FindUnexpectedDlls(string archiveRoot, string dllPath)
    {
        var expected = Path.GetFullPath(dllPath);
        return Directory
            .EnumerateFiles(archiveRoot, "*.dll", SearchOption.AllDirectories)
            .Where(path => !string.Equals(Path.GetFullPath(path), expected, StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetRelativePath(archiveRoot, path))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Take(6)
            .ToList();
    }

    private static List<string> FindMissingRequiredFiles(
        string packageRoot,
        string archiveRoot,
        ModReleaseEntry release)
    {
        var missing = new List<string>();
        var required = release.RequiredFiles ?? Array.Empty<ModReleaseFile>();
        foreach (var file in required)
        {
            var relative = file.RelativePath.Replace('/', Path.DirectorySeparatorChar);
            var candidate = FindRequiredFile(packageRoot, archiveRoot, relative);
            if (candidate is null)
            {
                missing.Add(file.RelativePath + " (missing)");
                continue;
            }

            var actual = ArtifactHasher.Sha256File(candidate);
            if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                missing.Add(file.RelativePath + " (altered)");
            }
        }

        return missing;
    }

    private static List<string> FindUnexpectedExecutables(string archiveRoot, ModReleaseEntry? release)
    {
        var unexpected = new List<string>();
        foreach (var path in Directory.EnumerateFiles(archiveRoot, "*.exe", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(path);
            var isPinnedHelper =
                release is not null &&
                string.Equals(name, OfficialModRelease.HelperExecutableName, StringComparison.OrdinalIgnoreCase) &&
                new FileInfo(path).Length == OfficialModRelease.HelperExecutableSize &&
                string.Equals(
                    ArtifactHasher.Sha256File(path),
                    OfficialModRelease.HelperExecutableSha256,
                    StringComparison.OrdinalIgnoreCase);
            if (!isPinnedHelper)
            {
                unexpected.Add(Path.GetRelativePath(archiveRoot, path));
            }
        }

        return unexpected.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).Take(6).ToList();
    }

    private static string? FindRequiredFile(string packageRoot, string archiveRoot, string relative)
    {
        var root = Path.GetFullPath(archiveRoot);
        var current = Path.GetFullPath(packageRoot);
        while (true)
        {
            var candidate = Path.Combine(current, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            if (string.Equals(current, root, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var parent = Directory.GetParent(current);
            if (parent is null ||
                !string.Equals(parent.FullName, root, StringComparison.OrdinalIgnoreCase) &&
                !parent.FullName.StartsWith(
                    root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            current = parent.FullName;
        }
    }

    private static bool HasLicenseText(string packageRoot, string archiveRoot)
    {
        var root = Path.GetFullPath(archiveRoot);
        var current = Path.GetFullPath(packageRoot);
        while (true)
        {
            foreach (var name in LicenseNames)
            {
                if (File.Exists(Path.Combine(current, name)))
                {
                    return true;
                }
            }

            if (string.Equals(current, root, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var parent = Directory.GetParent(current);
            if (parent is null)
            {
                return false;
            }

            var next = parent.FullName;
            if (!string.Equals(next, root, StringComparison.OrdinalIgnoreCase) &&
                !next.StartsWith(
                    root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            current = next;
        }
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
}
