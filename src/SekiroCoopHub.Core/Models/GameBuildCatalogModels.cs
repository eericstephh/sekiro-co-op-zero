namespace SekiroCoopHub.Core.Models;

/// <summary>
/// One independently established reference for a Sekiro game build. A reference only
/// counts when the enclosing catalog was verified against its trust root; an unsigned
/// or unsigned-catalog entry must never promote a build to supported or unsupported.
/// </summary>
public sealed record GameBuildReference(
    string BuildLabel,
    bool Supported,
    string EvidenceSource,
    string Detail,
    string? Sha256 = null,
    string? SteamBuildId = null);

public sealed class GameBuildCatalog
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public string? CatalogVersion { get; init; }
    public string? TrustRoot { get; init; }
    public IReadOnlyList<GameBuildReference> Entries { get; init; } = Array.Empty<GameBuildReference>();
}

public sealed record GameBuildCatalogStatus(
    bool IsTrusted,
    string Method,
    string Detail,
    GameBuildCatalog? Catalog)
{
    public static GameBuildCatalogStatus Untrusted(string method, string detail) =>
        new(false, method, detail, null);

    public static GameBuildCatalogStatus Trusted(GameBuildCatalog catalog, string method, string detail) =>
        new(true, method, detail, catalog);
}
