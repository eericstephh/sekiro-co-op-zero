namespace SekiroCoopHub.Core.Models;

public sealed record ModReleaseFile(string RelativePath, string Sha256, long? Size = null);

public sealed record ModReleaseEntry(
    string Version,
    string Sha256,
    string Source,
    string? ArchiveSha256 = null,
    string? BuildString = null,
    string? Provenance = null,
    string? SignatureStatus = null,
    long? DllSize = null,
    string? PublicSourceCommit = null,
    IReadOnlyList<ModReleaseFile>? RequiredFiles = null);

public sealed class ModReleaseCatalog
{
    public int SchemaVersion { get; init; } = 1;
    public string? CatalogVersion { get; init; }
    public IReadOnlyList<ModReleaseEntry> Releases { get; init; } = Array.Empty<ModReleaseEntry>();
}

public sealed record ModReleaseEvidence(
    bool IsVerified,
    string? VerifiedVersion,
    string Method,
    string Detail,
    ModReleaseEntry? Release = null,
    string? Sha256 = null)
{
    public static ModReleaseEvidence NotVerified(
        string detail,
        string method = "No trusted release catalog") =>
        new(false, null, method, detail);
}

public sealed record ModPackageEvidence(
    bool IsTrustedArchive,
    string Sha256,
    string Detail,
    ModReleaseEntry? Release = null,
    string Method = "SHA-256 of the selected ZIP");

public sealed record ModPackageContentsEvidence(
    bool IsTrusted,
    bool IsOfficialRelease,
    string? DllSha256,
    string? DllVersion,
    string Detail,
    ModReleaseEntry? Release = null,
    IReadOnlyList<ModIssue>? Issues = null)
{
    public bool CanInstall => Issues is null || !Issues.Any(i => i.Severity == IssueSeverity.Error);

    public static ModPackageContentsEvidence Rejected(string detail, string? dllSha256 = null) =>
        new(false, false, dllSha256, null, detail,
            Issues: new[] { new ModIssue("package-rejected", IssueSeverity.Error, detail) });
}

public static class OfficialModRelease
{
    public const string Version = "1.0.11-beta";
    public const string DllSha256 = "3ED47FCE431128E75FB52338CF2CAFA0C72FD4A73BCDC00F3843D00CD56749F5";

    // Community rebuild of the 1.0.11-beta source with three co-op fixes: NPC
    // dialogue reaches the joining player, both players get the same enemy
    // drops, and a boss fight's held start flags are only applied after the
    // join's load has settled (plus a "no player after load" diagnostic). Its
    // exe-size check is removed in the Rust source, so the launcher must never
    // binary-patch it and must keep it instead of the bundled official DLL.
    // Remote sound is still an open upstream issue.
    public const string CoopFixVersion = "1.0.11-beta (community build)";
    public const string CoopFixDllSha256 = "AE4083E1F2178DADCB4C052C84E1AC8105BECAEAB7A4F93FA57AC63054B92308";
    public const long CoopFixDllSize = 9_830_936;
    public const string CoopFixProvenance =
        "Community rebuild of the 1.0.11-beta co-op mod source: NPC dialogue is relayed to " +
        "joiners, enemy drops are identical for both players, and boss-join flag apply waits " +
        "for a settled world. Not an upstream binary.";

    // The exact DLL produced by the launcher's verified cracked-build patch
    // (official build with only the exe-size gate bypassed). Recognising this
    // hash keeps the mod "verified" after an intentional, reversible patch.
    // 0x23C9B2: 75 18 (jne wrong-size error) -> 90 90 (fall through to the
    // accepted-size path). The older EB 18 patch jumped *into* the error block
    // and made the mod report "Wrong Sekiro version" for every exe.
    public const string CrackedCompatDllSha256 = "324A197F9108F827895904E3201649C7E587A65AC574780E0EBFE11C33EE6D53";

    // Earlier launcher patch (EB 18) that broke the size gate; recognised only so
    // the launcher can repair it or replace it with a newer build.
    public const string LegacyInvertedDllSha256 =
        "4A09A9B73F6B09097CC7A8BD11576AACDC426B5AB07A0A6A42DCA72022CE5516";
    public const string ZipSha256 = "38C4FC4F36F685AD15B841647B731FCC43ACF5A6CBFD1F208BA08F39AA572074";
    public const string BuildString = "f7ada4353b";
    public const string PublicSourceVersion = "1.0.9-beta";
    public const string PublicSourceCommit = "ff0129c2524e91d8aec3aca0ffc3a42b8d9c7415";
    public const string ArchiveFileName = "sekiro-together-v1.0.11-beta.zip";
    public const string DllFileName = "sekiro_coop.dll";
    public const long DllSize = 5_417_984;
    public const string HelperExecutableName = "connection-test.exe";
    public const string HelperExecutableSha256 = "853078EA5792D32F66DC6A4D53C76F30E18711810EB2222475D2CDF79443D6B6";
    public const long HelperExecutableSize = 516_096;
    public const string SignatureStatus = "NotSigned";
    public const string Provenance =
        "Official release; source commit not publicly available for this binary.";

    public static IReadOnlyList<ModReleaseFile> RequiredFiles { get; } = new[]
    {
        new ModReleaseFile("LICENSE.txt",
            "26790A69121EEA16431CEFBA2FB1DD2A0DB2807C7008A1515FA34C04BDE7637C"),
        new ModReleaseFile("licenses/THIRD-PARTY.txt",
            "F258BBF66DF7990A0BC42830E669FC96C972F6F888C20D4C65656A31F2A34656"),
        new ModReleaseFile("licenses/LICENSE-MIT-NON-AI",
            "DCB97D212EEC4F234BD5E369A814F122B018CCA2497DD483FA783CB2610C6859"),
        new ModReleaseFile("licenses/LICENSE-ASL2-NON-AI",
            "9E77804A08BA5266BA07E5A0A2EB503B762AD7D5354C681D369E9E3659F9BAF4")
    };

    public static ModReleaseEntry Entry { get; } = new(
        Version,
        DllSha256,
        "GitHub release v1.0.11-beta",
        ZipSha256,
        BuildString,
        Provenance,
        SignatureStatus,
        DllSize,
        PublicSourceCommit,
        RequiredFiles);

    /// <summary>
    /// The co-op-fixed rebuild shipped in this package. Same version string so
    /// the DLL metadata check stays quiet, but a distinct hash and provenance.
    /// </summary>
    public static ModReleaseEntry CoopFixEntry { get; } = new(
        CoopFixVersion,
        CoopFixDllSha256,
        "Bundled community rebuild (co-op fixes)",
        null,
        BuildString,
        CoopFixProvenance,
        SignatureStatus,
        CoopFixDllSize,
        PublicSourceCommit,
        RequiredFiles);

    public static ModReleaseCatalog CreateCatalog() => new()
    {
        SchemaVersion = 1,
        CatalogVersion = "builtin-official-1.0.11-beta+coopfix",
        Releases = new[] { Entry, CoopFixEntry }
    };
}

public sealed class ModInstallManifest
{
    public int SchemaVersion { get; init; } = 1;
    public string Version { get; init; } = string.Empty;
    public string DllSha256 { get; init; } = string.Empty;
    public string? ArchiveSha256 { get; init; }
    public string Provenance { get; init; } = string.Empty;
    public string? BuildString { get; init; }
    public string? SignatureStatus { get; init; }
    public string? Source { get; init; }
    public bool ArchiveVerified { get; init; }
    public bool ReleaseVerified { get; init; }
    public DateTimeOffset InstalledUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed record InstalledModVersion(
    string RootPath,
    string Version,
    string DllSha256,
    string? ArchiveSha256,
    string Provenance,
    DateTimeOffset InstalledUtc,
    bool IsOfficialRelease,
    bool HasManifest)
{
    public string FolderName => Path.GetFileName(RootPath);

    public string VersionLabel => IsOfficialRelease
        ? $"{Version} (official hash verified)"
        : $"{Version} (unverified)";

    public string InstalledLabel => InstalledUtc == DateTimeOffset.MinValue
        ? "install time unknown"
        : $"installed {InstalledUtc.ToLocalTime():g}";
}
