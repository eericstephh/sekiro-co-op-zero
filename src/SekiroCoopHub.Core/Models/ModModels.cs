namespace SekiroCoopHub.Core.Models;

public enum ModCompatibility
{
    NotFound,
    Incomplete,
    Unverified,
    Unsupported,
    Compatible
}

public sealed record ModIssue(string Code, IssueSeverity Severity, string Message);

public sealed class ModInstallation
{
    public ModCompatibility Compatibility { get; init; } = ModCompatibility.NotFound;
    public string? RootPath { get; init; }
    public string? DllPath { get; init; }
    public string? SettingsPath { get; init; }
    public string? Me3ProfilePath { get; init; }
    public string? LicensePath { get; init; }
    public string? Version { get; init; }
    public bool SettingsFileExists { get; init; }
    public bool Me3ProfileExists { get; init; }
    public bool DllDetected { get; init; }
    public bool DllStructurallyValid { get; init; }
    public bool VersionIdentified { get; init; }
    public bool VersionVerified { get; init; }
    public bool GameCompatibilityVerified { get; init; }
    public string? DllValidationDetail { get; init; }
    public string? ReleaseVerificationMethod { get; init; }
    public string? ReleaseVerificationDetail { get; init; }
    public string? DllSha256 { get; init; }
    public string? ArchiveSha256 { get; init; }
    public string? ReleaseProvenance { get; init; }
    public string? ReleaseBuildString { get; init; }
    public string? ReleaseSignatureStatus { get; init; }
    public DateTimeOffset? InstalledUtc { get; init; }
    public bool ArchiveVerified { get; init; }
    public IReadOnlyList<ModIssue> Issues { get; init; } = Array.Empty<ModIssue>();
    public DateTimeOffset CheckedUtc { get; init; } = DateTimeOffset.UtcNow;

    public string DisplayVersion => string.IsNullOrWhiteSpace(Version) ? "unknown" : Version!;

    public string FingerprintDisplay => string.IsNullOrWhiteSpace(DllSha256)
        ? "not available"
        : DllSha256![..12].ToLowerInvariant();

    public string StatusTitle => Compatibility switch
    {
        ModCompatibility.Compatible => $"Sekiro Co-op {DisplayVersion} (official release hash verified)",
        ModCompatibility.Unverified => $"Sekiro Co-op {DisplayVersion} (release unverified)",
        ModCompatibility.Incomplete => "Mod installation incomplete",
        ModCompatibility.Unsupported => "Unsupported mod build",
        _ => "Sekiro Co-op not configured"
    };

    public string StatusDetail => Compatibility switch
    {
        ModCompatibility.Compatible =>
            "sekiro_coop.dll matches the pinned official release hash. " +
            "This verifies the artifact only; game build compatibility is evaluated separately.",
        ModCompatibility.Unverified =>
            ReleaseVerificationDetail ??
            "sekiro_coop.dll is present, but its release could not be verified against a trusted catalog. " +
            "Multiplayer compatibility is not claimed and modded launch stays blocked.",
        ModCompatibility.Incomplete when DllDetected =>
            DllValidationDetail ??
            "sekiro_coop.dll was found, but it is not a valid Windows DLL and will not be used.",
        ModCompatibility.Incomplete =>
            "The folder does not contain a complete Sekiro Co-op install (sekiro_coop.dll).",
        ModCompatibility.Unsupported =>
            "The installed DLL cannot be used by this launcher.",
        _ => "Choose the folder that contains sekiro_coop.dll, or install the official release ZIP."
    };
}

public sealed class ModProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New profile";
    public string Description { get; set; } = string.Empty;
    public string? ModRootPath { get; set; }
    public TransportMode Transport { get; set; } = TransportMode.Udp;
    public string HostAddress { get; set; } = string.Empty;
    public int UdpPort { get; set; } = 28100;
    public int MaxPlayers { get; set; } = 4;
    public string PlayerName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public Dictionary<string, string> GameplayOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public ModProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Description = Description,
        ModRootPath = ModRootPath,
        Transport = Transport,
        HostAddress = HostAddress,
        UdpPort = UdpPort,
        MaxPlayers = MaxPlayers,
        PlayerName = PlayerName,
        Password = Password,
        GameplayOverrides = new Dictionary<string, string>(GameplayOverrides, StringComparer.OrdinalIgnoreCase),
        CreatedUtc = CreatedUtc,
        UpdatedUtc = UpdatedUtc
    };

    public void CopyValuesFrom(ModProfile other)
    {
        Name = other.Name;
        Description = other.Description;
        ModRootPath = other.ModRootPath;
        Transport = other.Transport;
        HostAddress = other.HostAddress;
        UdpPort = other.UdpPort;
        MaxPlayers = other.MaxPlayers;
        PlayerName = other.PlayerName;
        Password = other.Password;
        GameplayOverrides = new Dictionary<string, string>(other.GameplayOverrides, StringComparer.OrdinalIgnoreCase);
        UpdatedUtc = DateTimeOffset.UtcNow;
    }
}

public sealed class ModSettingsSnapshot
{
    public IReadOnlyDictionary<string, string> Values { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public bool FileExists { get; init; }
    public string? Path { get; init; }
}
