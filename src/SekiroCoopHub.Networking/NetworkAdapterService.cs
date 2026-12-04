using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Networking;

public sealed record AdapterClassification(
    bool IsVirtual,
    ZeroTierConfidence ZeroTierConfidence,
    string? ZeroTierReason);

public sealed class NetworkAdapterService : INetworkAdapterService
{
    private static readonly string[] ZeroTierMarkers = { "zerotier" };
    private static readonly string[] VirtualMarkers =
    {
        "hyper-v", "vmware", "virtualbox", "vbox", "vpn", "tap-windows", "tap adapter",
        "wintun", "wireguard", "tailscale", "radmin", "openvpn", "zerotier", "docker",
        "loopback", "npcap", "virtual"
    };

    public Task<IReadOnlyList<NetworkAdapterInfo>> GetAdaptersAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = new List<NetworkAdapterInfo>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            var properties = nic.GetIPProperties();
            var unicast = properties.UnicastAddresses
                .Where(a => IsUsableIpv4(a.Address))
                .ToList();
            var addresses = unicast.Select(a => a.Address).ToList();
            var primaryPrefix = unicast.FirstOrDefault()?.PrefixLength;

            if (nic.OperationalStatus != OperationalStatus.Up && addresses.Count == 0)
            {
                continue;
            }

            var classification = Classify(nic.Name, nic.Description, nic.NetworkInterfaceType, addresses, nic.GetPhysicalAddress().ToString());
            long speed;
            try
            {
                speed = nic.Speed;
            }
            catch (Exception)
            {
                speed = 0;
            }

            result.Add(new NetworkAdapterInfo
            {
                Id = nic.Id,
                Name = nic.Name,
                Description = nic.Description,
                InterfaceType = nic.NetworkInterfaceType,
                IsOperational = nic.OperationalStatus == OperationalStatus.Up,
                IsLoopback = false,
                IsVirtual = classification.IsVirtual,
                ZeroTierConfidence = classification.ZeroTierConfidence,
                ZeroTierReason = classification.ZeroTierReason,
                MacAddress = string.IsNullOrEmpty(nic.GetPhysicalAddress().ToString())
                    ? null
                    : string.Join(":", nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2"))),
                IPv4Addresses = addresses,
                PrimaryIPv4 = addresses.FirstOrDefault()?.ToString(),
                PrimaryPrefixLength = primaryPrefix,
                SpeedBitsPerSecond = speed
            });
        }

        return Task.FromResult<IReadOnlyList<NetworkAdapterInfo>>(result
            .OrderByDescending(a => a.ZeroTierConfidence)
            .ThenByDescending(a => a.IsOperational)
            .ThenBy(a => a.IsVirtual)
            .ThenBy(a => a.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList());
    }

    public NetworkAdapterInfo? PickPreferred(
        IReadOnlyList<NetworkAdapterInfo> adapters,
        string? preferredId,
        bool preferZeroTier)
    {
        var usable = adapters.Where(a => a.HasUsableIpv4).ToList();
        if (preferZeroTier)
        {
            // ZeroTier is a routing requirement, not a hint: when a ZeroTier adapter is
            // present it wins even over a previously saved physical adapter id.
            var zeroTier = usable
                .Where(a => a.IsZeroTier)
                .OrderByDescending(a => a.ZeroTierConfidence)
                .ToList();
            if (zeroTier.Count > 0)
            {
                var storedZeroTier = zeroTier.FirstOrDefault(a =>
                    !string.IsNullOrWhiteSpace(preferredId) &&
                    string.Equals(a.Id, preferredId, StringComparison.OrdinalIgnoreCase));
                return storedZeroTier ?? zeroTier[0];
            }
        }

        var preferred = usable.FirstOrDefault(a =>
            !string.IsNullOrWhiteSpace(preferredId) &&
            string.Equals(a.Id, preferredId, StringComparison.OrdinalIgnoreCase));
        if (preferred is not null)
        {
            return preferred;
        }

        return usable.FirstOrDefault(a => !a.IsVirtual)
               ?? usable.FirstOrDefault();
    }

    public static AdapterClassification Classify(
        string name,
        string description,
        NetworkInterfaceType type,
        IReadOnlyList<IPAddress>? addresses = null,
        string? mac = null)
    {
        var combined = $"{name} {description}";
        var zeroTier = ZeroTierConfidence.None;
        string? reason = null;
        if (ZeroTierMarkers.Any(m => description.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            zeroTier = ZeroTierConfidence.ConfirmedByDescription;
            reason = "Adapter description contains the ZeroTier vendor marker.";
        }
        else if (ZeroTierMarkers.Any(m => name.Contains(m, StringComparison.OrdinalIgnoreCase)))
        {
            zeroTier = ZeroTierConfidence.Likely;
            reason = "Adapter name contains the ZeroTier marker; the NDIS description does not. Verify the selected IP.";
        }
        else if (type == NetworkInterfaceType.Tunnel && addresses is { Count: > 0 } &&
                 addresses.Any(a => a.AddressFamily == AddressFamily.InterNetwork))
        {
            // A generic tunnel with an IPv4 address is not claimed as ZeroTier. The user can
            // select it manually; this only records that it may be a VPN adapter.
            reason = "Generic tunnel adapter; not identified as ZeroTier.";
        }

        var isVirtual = ZeroTierMarkers.Any(m => combined.Contains(m, StringComparison.OrdinalIgnoreCase))
                        || VirtualMarkers.Any(m => combined.Contains(m, StringComparison.OrdinalIgnoreCase))
                        || type is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp;

        return new AdapterClassification(isVirtual, zeroTier, reason);
    }

    private static bool IsUsableIpv4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        if (bytes[0] == 127 || (bytes[0] == 169 && bytes[1] == 254))
        {
            return false;
        }

        return !address.Equals(IPAddress.Any);
    }
}
