namespace SekiroCoopHub.Core.Models;

public enum ZeroTierServiceState
{
    NotInstalled,
    Unknown,
    Stopped,
    Running
}

/// <summary>
/// Honest snapshot of the local ZeroTier One client. "Online" means this PC has a
/// usable address on a ZeroTier virtual port, which is exactly what the co-op mod
/// needs; it is not a statement about another player's reachability.
/// </summary>
public sealed class ZeroTierStatus
{
    public bool IsInstalled { get; init; }
    public ZeroTierServiceState ServiceState { get; init; } = ZeroTierServiceState.Unknown;
    public bool IsOnline { get; init; }
    public string? NetworkId { get; init; }
    public string? Address { get; init; }
    public string? AdapterName { get; init; }
    public string? InstallPath { get; init; }
    public string Detail { get; init; } = "ZeroTier status was not read.";
    public DateTimeOffset CheckedUtc { get; init; } = DateTimeOffset.UtcNow;

    public bool CanConnect => IsInstalled && (!IsOnline || ServiceState != ZeroTierServiceState.Running);

    public string StateLabel => !IsInstalled
        ? "Not installed"
        : ServiceState == ZeroTierServiceState.Stopped
            ? "Service stopped"
            : IsOnline
                ? "Connected"
                : ServiceState == ZeroTierServiceState.Running
                    ? "Service running - no network address"
                    : "Unknown";
}

public sealed record ZeroTierActionResult(
    bool Success,
    string Message,
    ZeroTierStatus? Status = null)
{
    public static ZeroTierActionResult Fail(string message, ZeroTierStatus? status = null) =>
        new(false, message, status);
}
