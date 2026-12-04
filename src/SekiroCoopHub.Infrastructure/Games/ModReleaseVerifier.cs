using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class NoModReleaseCatalogProvider : IModReleaseCatalogProvider
{
    public ModReleaseCatalog? Load() => null;
}

public sealed class OfficialModReleaseCatalogProvider : IModReleaseCatalogProvider
{
    public ModReleaseCatalog? Load() => OfficialModRelease.CreateCatalog();
}

public sealed class ModReleaseVerifier : IModReleaseVerifier
{
    private readonly IModReleaseCatalogProvider _catalogProvider;
    private readonly IAppLogger _logger;

    public ModReleaseVerifier(IModReleaseCatalogProvider catalogProvider, IAppLogger logger)
    {
        _catalogProvider = catalogProvider;
        _logger = logger;
    }

    public ModReleaseEvidence Verify(string dllPath)
    {
        ModReleaseCatalog? catalog;
        try
        {
            catalog = _catalogProvider.Load();
        }
        catch (Exception ex)
        {
            _logger.Error("ModVerify", "The trusted release catalog could not be loaded.", ex);
            return ModReleaseEvidence.NotVerified(
                "The trusted Sekiro Co-op release catalog could not be loaded, so this DLL cannot be verified.",
                "Trusted release catalog unavailable");
        }

        if (catalog is null)
        {
            return ModReleaseEvidence.NotVerified(
                "No trusted Sekiro Co-op release catalog is configured on this machine. " +
                "The launcher does not claim compatibility for an unverified DLL.");
        }

        var validEntries = catalog.Releases
            .Where(e => IsSha256(e.Sha256) && !string.IsNullOrWhiteSpace(e.Version))
            .ToList();
        if (validEntries.Count == 0)
        {
            return ModReleaseEvidence.NotVerified(
                "The trusted release catalog contains no usable SHA-256 entries, so this DLL cannot be verified.");
        }

        string actualHash;
        try
        {
            actualHash = ArtifactHasher.Sha256File(dllPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("ModVerify", "sekiro_coop.dll could not be hashed.", ex);
            return ModReleaseEvidence.NotVerified(
                $"sekiro_coop.dll could not be read for verification: {ex.Message}");
        }

        var match = validEntries.FirstOrDefault(
            e => string.Equals(e.Sha256.Trim(), actualHash, StringComparison.OrdinalIgnoreCase));
        if (match is null &&
            string.Equals(actualHash, OfficialModRelease.CrackedCompatDllSha256, StringComparison.OrdinalIgnoreCase))
        {
            _logger.Info(
                "ModVerify",
                "sekiro_coop.dll matches the launcher's verified cracked-build compatibility patch.");
            return new ModReleaseEvidence(
                true,
                $"{OfficialModRelease.Version} (cracked compat)",
                "SHA-256 match: official build plus the launcher's exe-size compatibility patch",
                "sekiro_coop.dll is the official release with the launcher's verified, reversible " +
                "exe-size compatibility patch. The game itself must still be Sekiro 1.06.",
                null,
                actualHash);
        }

        if (match is null)
        {
            _logger.Warn(
                "ModVerify",
                $"sekiro_coop.dll SHA-256 {actualHash} does not match any of {validEntries.Count} trusted catalog entries.");
            return new ModReleaseEvidence(
                false,
                null,
                "SHA-256 match against the trusted release catalog",
                $"sekiro_coop.dll does not match any of the {validEntries.Count} trusted release entries " +
                $"(SHA-256 {actualHash}). The launcher cannot verify this build.",
                null,
                actualHash);
        }

        var catalogLabel = string.IsNullOrWhiteSpace(catalog.CatalogVersion)
            ? string.Empty
            : $" Catalog {catalog.CatalogVersion}.";
        _logger.Info(
            "ModVerify",
            $"sekiro_coop.dll matched trusted release {match.Version} (source: {match.Source}).");
        return new ModReleaseEvidence(
            true,
            match.Version,
            "SHA-256 match against the trusted release catalog",
            $"sekiro_coop.dll matches the trusted release entry for {match.Version} " +
            $"(source: {match.Source}).{catalogLabel}",
            match,
            actualHash);
    }

    internal static bool IsSha256(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length != 64)
        {
            return false;
        }

        return value.All(Uri.IsHexDigit);
    }
}
