using System.Security.Cryptography;
using System.Text.Json;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

/// <summary>
/// Loads an optionally installed build catalog from the launcher's roaming folder.
/// A catalog is only trusted when a trust root public key is present and the catalog
/// bytes verify against the detached signature. Nothing is shipped by default, so a
/// fresh installation keeps every unknown build unavailable for modded launch.
/// </summary>
public sealed class FileGameBuildCatalogProvider : IGameBuildCatalogProvider
{
    public const string CatalogFileName = "sekiro-builds.json";
    public const string SignatureFileName = "sekiro-builds.sig";
    public const string TrustRootFileName = "trust-root.pem";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly AppPaths _paths;
    private readonly IAppLogger _logger;

    public FileGameBuildCatalogProvider(AppPaths paths, IAppLogger logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public string CatalogDirectory => Path.Combine(_paths.RoamingRoot, "build-catalog");
    public string CatalogPath => Path.Combine(CatalogDirectory, CatalogFileName);
    public string SignaturePath => Path.Combine(CatalogDirectory, SignatureFileName);
    public string TrustRootPath => Path.Combine(CatalogDirectory, TrustRootFileName);

    public GameBuildCatalogStatus Load()
    {
        try
        {
            return LoadCore();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException
                                       or FormatException or JsonException)
        {
            _logger.Warn("GameBuild", "The build catalog could not be read; game builds stay unknown.", ex);
            return GameBuildCatalogStatus.Untrusted(
                "Build catalog read failed",
                "The installed build catalog could not be read, so no game build is verified.");
        }
    }

    private GameBuildCatalogStatus LoadCore()
    {
        if (!File.Exists(CatalogPath))
        {
            return GameBuildCatalogStatus.Untrusted(
                "No trusted build catalog",
                "No trusted Sekiro build catalog is installed. The actual game build stays unknown and the modded launch stays blocked. " +
                $"Expected files in {CatalogDirectory}.");
        }

        var raw = File.ReadAllBytes(CatalogPath);
        var catalog = JsonSerializer.Deserialize<GameBuildCatalog>(raw, JsonOptions);
        if (catalog is null)
        {
            return GameBuildCatalogStatus.Untrusted(
                "Build catalog invalid",
                "The build catalog is empty or malformed.");
        }

        var validation = Validate(catalog);
        if (validation is not null)
        {
            _logger.Warn("GameBuild", $"Rejected the build catalog: {validation}");
            return GameBuildCatalogStatus.Untrusted("Build catalog invalid", validation);
        }

        if (!File.Exists(TrustRootPath))
        {
            return GameBuildCatalogStatus.Untrusted(
                "No trust root",
                $"The build catalog is ignored because {TrustRootFileName} is missing. " +
                "Only catalogs signed by a defined trust root may verify a game build.");
        }

        if (!File.Exists(SignaturePath))
        {
            return GameBuildCatalogStatus.Untrusted(
                "Build catalog not signed",
                "The build catalog is ignored because no detached signature is present. " +
                "Unsigned catalogs never verify a game build.");
        }

        var signature = Convert.FromBase64String(File.ReadAllText(SignaturePath).Trim());
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(TrustRootPath));
        if (!rsa.VerifyData(raw, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        {
            _logger.Warn("GameBuild", "The build catalog signature did not verify.");
            return GameBuildCatalogStatus.Untrusted(
                "Build catalog signature invalid",
                "The build catalog signature did not verify against the configured trust root.");
        }

        _logger.Info(
            "GameBuild",
            $"Loaded signed build catalog '{catalog.CatalogVersion}' (trust root '{catalog.TrustRoot}', {catalog.Entries.Count} entries).");
        return GameBuildCatalogStatus.Trusted(
            catalog,
            $"Signed build catalog {catalog.CatalogVersion}",
            $"Trust root '{catalog.TrustRoot}' verified the catalog signature.");
    }

    private static string? Validate(GameBuildCatalog catalog)
    {
        if (catalog.SchemaVersion != GameBuildCatalog.CurrentSchemaVersion)
        {
            return $"Unsupported build catalog schema version {catalog.SchemaVersion}.";
        }

        if (string.IsNullOrWhiteSpace(catalog.CatalogVersion) || string.IsNullOrWhiteSpace(catalog.TrustRoot))
        {
            return "The build catalog must declare both a catalog version and a trust root.";
        }

        foreach (var entry in catalog.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.BuildLabel) ||
                string.IsNullOrWhiteSpace(entry.EvidenceSource) ||
                string.IsNullOrWhiteSpace(entry.Detail))
            {
                return "Every build catalog entry needs a build label, an evidence source and a detail.";
            }

            if (string.IsNullOrWhiteSpace(entry.Sha256) && string.IsNullOrWhiteSpace(entry.SteamBuildId))
            {
                return $"Build catalog entry '{entry.BuildLabel}' has no SHA-256 or Steam build id to match against.";
            }

            if (!string.IsNullOrWhiteSpace(entry.Sha256) && !IsHex64(entry.Sha256))
            {
                return $"Build catalog entry '{entry.BuildLabel}' has a SHA-256 that is not 64 hexadecimal characters.";
            }
        }

        return null;
    }

    private static bool IsHex64(string value) =>
        value.Length == 64 && value.All(Uri.IsHexDigit);
}
