using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.ModIntegration;

/// <summary>
/// The portable ZIP ships the complete Sekiro Co-op 1.0.11-beta package in a
/// <c>mods\sekiro-coop</c> folder next to the launcher. On first run this
/// service copies it into the user's mod folder, so nobody has to install the mod
/// by hand or fetch a separate archive. The user's settings and an intentionally
/// patched DLL are left alone; a different DLL is backed up before it is replaced.
/// </summary>
public sealed class BundledModBootstrapService : IBundledModBootstrapService
{
    private readonly AppPaths _paths;
    private readonly IAppLogger _logger;

    public BundledModBootstrapService(AppPaths paths, IAppLogger logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public Task<string?> EnsureBundledModAsync(
        string? configuredRoot,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var payloadRoot = Path.Combine(AppContext.BaseDirectory, "mods", "sekiro-coop");
        var payloadDll = Path.Combine(payloadRoot, AppConstants.ModDllName);
        if (!File.Exists(payloadDll))
        {
            _logger.Debug("ModBootstrap",
                "No bundled Sekiro Co-op package next to the launcher; skipping first-run install.");
            return Task.FromResult<string?>(null);
        }

        var target = ResolveTarget(configuredRoot);
        try
        {
            Directory.CreateDirectory(target);
            var targetDll = Path.Combine(target, AppConstants.ModDllName);

            if (File.Exists(targetDll))
            {
                var hash = ArtifactHasher.Sha256File(targetDll);
                var payloadHash = ArtifactHasher.Sha256File(payloadDll);
                // This package ships a newer build than earlier ZIPs (official
                // 1.0.11-beta or its cracked-build patch), so an older install
                // must be upgraded. A DLL the user built themselves is kept.
                var shipped = string.Equals(hash, OfficialModRelease.DllSha256, StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(hash, OfficialModRelease.CrackedCompatDllSha256, StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(hash, CrackedBuildCompatibilityService.LegacyInvertedDllSha256,
                                  StringComparison.OrdinalIgnoreCase);

                if (!string.Equals(hash, payloadHash, StringComparison.OrdinalIgnoreCase) && shipped)
                {
                    var backup = targetDll + ".replaced-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
                    File.Move(targetDll, backup);
                    _logger.Info("ModBootstrap",
                        $"Updated the installed Sekiro Co-op build ({hash[..12]}) to the bundled co-op-fixed build; " +
                        $"the previous DLL is kept at {backup}.");
                }
            }

            var dllMissing = !File.Exists(targetDll);
            var copied = CopyPackage(payloadRoot, target, overwriteDll: dllMissing);

            if (dllMissing)
            {
                _logger.Info("ModBootstrap",
                    $"Installed the bundled Sekiro Co-op {OfficialModRelease.Version} into {target} " +
                    $"({copied} file(s)). No manual mod install is needed.");
            }
            else if (copied > 0)
            {
                _logger.Info("ModBootstrap",
                    $"Completed the Sekiro Co-op package in {target} ({copied} missing file(s) restored).");
            }

            return Task.FromResult<string?>(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("ModBootstrap", $"Could not prepare the bundled mod in {target}.", ex);
            return Task.FromResult<string?>(null);
        }
    }

    private string ResolveTarget(string? configuredRoot)
    {
        // A configured root that no longer exists (moved ZIP, deleted folder) must
        // not win over the bundled copy, or the mod would appear to be missing.
        if (!string.IsNullOrWhiteSpace(configuredRoot) && Directory.Exists(configuredRoot))
        {
            if (File.Exists(Path.Combine(configuredRoot, AppConstants.ModDllName)))
            {
                return configuredRoot;
            }

            var child = Directory.EnumerateDirectories(configuredRoot)
                .Where(d => File.Exists(Path.Combine(d, AppConstants.ModDllName)))
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (child is not null)
            {
                return child;
            }

            return configuredRoot;
        }

        return Path.Combine(_paths.ModsDirectory, "sekiro-coop");
    }

    /// <summary>
    /// Copies the release files. The DLL is copied only when the target has none
    /// (or an unrecognised one was just moved aside); everything else is restored
    /// when missing so a half-copied folder still verifies as the official release.
    /// </summary>
    private static int CopyPackage(string payloadRoot, string target, bool overwriteDll)
    {
        var copied = 0;
        var directories = new List<string> { payloadRoot };
        directories.AddRange(Directory.EnumerateDirectories(payloadRoot, "*", SearchOption.AllDirectories));

        foreach (var directory in directories)
        {
            var relativeDirectory = Path.GetRelativePath(payloadRoot, directory);
            var destinationDirectory = relativeDirectory == "."
                ? target
                : Path.Combine(target, relativeDirectory);
            Directory.CreateDirectory(destinationDirectory);

            foreach (var source in Directory.EnumerateFiles(directory))
            {
                var name = Path.GetFileName(source);
                if (name.Equals(AppConstants.ModDllName, StringComparison.OrdinalIgnoreCase) && !overwriteDll)
                {
                    continue;
                }

                var destination = Path.Combine(destinationDirectory, name);
                if (File.Exists(destination))
                {
                    continue;
                }

                File.Copy(source, destination, overwrite: true);
                copied++;
            }
        }

        return copied;
    }
}
