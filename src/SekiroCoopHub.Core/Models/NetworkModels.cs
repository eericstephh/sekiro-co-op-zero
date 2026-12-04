using System.Net;
using System.Net.NetworkInformation;

namespace SekiroCoopHub.Core.Models;

public enum TransportMode
{
    Auto,
    Steam,
    Udp
}

public static class TransportModes
{
    public static string ToIni(TransportMode mode) => mode switch
    {
        TransportMode.Auto => "auto",
        TransportMode.Steam => "steam",
        TransportMode.Udp => "udp",
        _ => "auto"
    };

    public static bool TryParse(string? value, out TransportMode mode)
    {
        switch ((value ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "auto":
            case "":
                mode = TransportMode.Auto;
                return true;
            case "steam":
                mode = TransportMode.Steam;
                return true;
            case "udp":
                mode = TransportMode.Udp;
                return true;
            default:
                mode = TransportMode.Auto;
                return false;
        }
    }
}

public enum ZeroTierConfidence
{
    None,
    Possible,
    Likely,
    ConfirmedByDescription
}

public sealed class NetworkAdapterInfo
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public NetworkInterfaceType InterfaceType { get; init; }
    public bool IsOperational { get; init; }
    public bool IsLoopback { get; init; }
    public bool IsVirtual { get; init; }
    public ZeroTierConfidence ZeroTierConfidence { get; init; }
    public string? ZeroTierReason { get; init; }
    public string? MacAddress { get; init; }
    public IReadOnlyList<IPAddress> IPv4Addresses { get; init; } = Array.Empty<IPAddress>();
    public string? PrimaryIPv4 { get; init; }
    public int? PrimaryPrefixLength { get; init; }
    public long SpeedBitsPerSecond { get; init; }

    public bool HasUsableIpv4 => !string.IsNullOrWhiteSpace(PrimaryIPv4);
    public bool IsZeroTier => ZeroTierConfidence != ZeroTierConfidence.None;

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Description : Name;

    public string AdapterKind => IsZeroTier
        ? "ZeroTier"
        : IsVirtual
            ? "Virtual / VPN"
            : InterfaceType switch
            {
                NetworkInterfaceType.Wireless80211 => "Wi-Fi",
                NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet => "Ethernet",
                NetworkInterfaceType.Tunnel => "Tunnel",
                _ => InterfaceType.ToString()
            };
}

public enum DiagnosticStatus
{
    Passed,
    Warning,
    Failed,
    Inconclusive
}

public sealed record DiagnosticStep(string Name, DiagnosticStatus Status, string Detail);

public sealed class UdpDiagnosticResult
{
    public DiagnosticStatus Status { get; init; } = DiagnosticStatus.Inconclusive;
    public string Summary { get; init; } = string.Empty;
    public string? Endpoint { get; init; }
    public IReadOnlyList<DiagnosticStep> Steps { get; init; } = Array.Empty<DiagnosticStep>();
    public DateTimeOffset CompletedUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class EndpointValidation
{
    public bool IsValid { get; init; }
    public string? Error { get; init; }
    public IPEndPoint? Endpoint { get; init; }
    public string Normalized { get; init; } = string.Empty;

    public static EndpointValidation Invalid(string error) => new() { IsValid = false, Error = error };
}

public sealed class JoinCodeInfo
{
    public string? Address { get; init; }
    public int Port { get; init; }
    public string Raw { get; init; } = string.Empty;
    public string? FilePath { get; init; }
    public DateTimeOffset? WrittenUtc { get; init; }
    public bool Exists => !string.IsNullOrWhiteSpace(Raw);
}
