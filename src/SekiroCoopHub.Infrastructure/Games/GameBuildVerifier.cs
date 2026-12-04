using System.Security.Cryptography;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

/// <summary>
/// Decides multiplayer build compatibility only from a trusted, signed build catalog.
/// Windows executable metadata, PE timestamps and the presence of a Steam manifest are
/// never used as proof; without a verified catalog match the build stays Unknown.
/// </summary>
public sealed class GameBuildVerifier : IGameBuildVerifier
{
    private readonly IGameBuildCatalogProvider _catalogProvider;
    private readonly IAppLogger _logger;

    public GameBuildVerifier(IGameBuildCatalogProvider catalogProvider, IAppLogger logger)
    {
        _catalogProvider = catalogProvider;
        _logger = logger;
    }

    public GameBuildEvidence Verify(string? executablePath, string? steamBuildId)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            return GameBuildEvidence.Unknown;
        }

        GameBuildCatalogStatus status;
        try
        {
            status = _catalogProvider.Load();
        }
        catch (Exception ex)
        {
            _logger.Warn("GameBuild", "The build catalog provider failed; the game build stays unknown.", ex);
            return GameBuildEvidence.Unknown;
        }

        if (!status.IsTrusted || status.Catalog is null)
        {
            _logger.Info("GameBuild", $"No trusted build catalog: {status.Detail}");
            return string.IsNullOrWhiteSpace(steamBuildId)
                ? GameBuildEvidence.Unknown
                : GameBuildEvidence.UnknownFromManifest(steamBuildId);
        }

        var hash = TryComputeSha256(executablePath);
        foreach (var entry in status.Catalog.Entries)
        {
            var matchedBy = Match(entry, hash, steamBuildId);
            if (matchedBy is null)
            {
                continue;
            }

            var method = $"Trusted build catalog ({status.Catalog.CatalogVersion})";
            var detail =
                $"{entry.Detail} Evidence: {entry.EvidenceSource}. Matched by {matchedBy}.";
            _logger.Info(
                "GameBuild",
                $"Trusted catalog entry '{entry.BuildLabel}' matched by {matchedBy}; supported={entry.Supported}.");
            return entry.Supported
                ? GameBuildEvidence.VerifiedSupported(entry.BuildLabel, method, detail)
                : GameBuildEvidence.VerifiedUnsupported(entry.BuildLabel, method, detail);
        }

        _logger.Info("GameBuild", "No trusted build catalog entry matched this executable.");
        return new GameBuildEvidence(
            GameBuildTrust.Unknown,
            null,
            "Trusted build catalog (no match)",
            "A trusted build catalog is installed, but none of its entries matches this executable's SHA-256" +
            (string.IsNullOrWhiteSpace(steamBuildId) ? string.Empty : $" or Steam build id {steamBuildId}") +
            ". The game build remains unknown and the modded launch stays blocked.");
    }

    private static string? Match(GameBuildReference entry, string? hash, string? steamBuildId)
    {
        if (!string.IsNullOrWhiteSpace(entry.Sha256) && hash is not null &&
            string.Equals(entry.Sha256, hash, StringComparison.OrdinalIgnoreCase))
        {
            return "SHA-256";
        }

        if (!string.IsNullOrWhiteSpace(entry.SteamBuildId) && !string.IsNullOrWhiteSpace(steamBuildId) &&
            string.Equals(entry.SteamBuildId.Trim(), steamBuildId.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return "Steam build id";
        }

        return null;
    }

    private string? TryComputeSha256(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("GameBuild", "Could not hash the game executable; the build stays unknown.", ex);
            return null;
        }
    }
}
