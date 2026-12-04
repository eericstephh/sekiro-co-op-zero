namespace SekiroCoopHub.Core.Models;

public enum Me3TrustState
{
    NotFound,
    ConfiguredMissing,
    ConfiguredInvalid,
    DiscoveredUnverified,
    ConfiguredValid
}

public enum Me3DiscoverySource
{
    None,
    ConfiguredPath,
    Registry,
    LocalPrograms,
    PathEnvironment,
    BundledFolder
}

public sealed record Me3InstallLocation(string Path, Me3DiscoverySource Source);

public sealed record Me3Candidate(
    string Path,
    Me3DiscoverySource Source,
    bool IsValidExecutable,
    string Detail);

public sealed record Me3Resolution(
    Me3TrustState State,
    string? Path,
    Me3DiscoverySource Source,
    IReadOnlyList<Me3Candidate> Candidates,
    string Detail)
{
    public bool IsTrusted => State == Me3TrustState.ConfiguredValid;

    public bool RequiresConfirmation => State == Me3TrustState.DiscoveredUnverified;

    public static Me3Resolution NotFound(string detail) =>
        new(Me3TrustState.NotFound, null, Me3DiscoverySource.None, Array.Empty<Me3Candidate>(), detail);
}
