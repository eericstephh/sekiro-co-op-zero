using System.Net.NetworkInformation;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Networking;

namespace SekiroCoopHub.Tests;

public sealed class NetworkAdapterServiceTests
{
    [Fact]
    public void ConfirmsZeroTierFromNdisDescription()
    {
        var result = NetworkAdapterService.Classify(
            "Ethernet 3",
            "ZeroTier Virtual Port",
            NetworkInterfaceType.Ethernet);

        Assert.Equal(ZeroTierConfidence.ConfirmedByDescription, result.ZeroTierConfidence);
        Assert.True(result.IsVirtual);
        Assert.False(string.IsNullOrWhiteSpace(result.ZeroTierReason));
    }

    [Fact]
    public void TreatsNameOnlyZeroTierAsLikely()
    {
        var result = NetworkAdapterService.Classify(
            "ZeroTier Connection",
            "Generic NDIS Adapter",
            NetworkInterfaceType.Ethernet);

        Assert.Equal(ZeroTierConfidence.Likely, result.ZeroTierConfidence);
        Assert.Contains("Verify", result.ZeroTierReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DoesNotClaimGenericTunnelAsZeroTier()
    {
        var result = NetworkAdapterService.Classify(
            "Tunnel Adapter",
            "Microsoft Tunnelling Miniport",
            NetworkInterfaceType.Tunnel,
            new[] { System.Net.IPAddress.Parse("10.0.0.2") });

        Assert.Equal(ZeroTierConfidence.None, result.ZeroTierConfidence);
        Assert.True(result.IsVirtual);
        Assert.Contains("not identified as ZeroTier", result.ZeroTierReason!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PhysicalEthernetIsNeitherVirtualNorZeroTier()
    {
        var result = NetworkAdapterService.Classify(
            "Ethernet", "Realtek Gaming 2.5GbE Family Controller", NetworkInterfaceType.Ethernet);
        Assert.False(result.IsVirtual);
        Assert.Equal(ZeroTierConfidence.None, result.ZeroTierConfidence);
    }

    [Fact]
    public void PickPreferredHonoursExplicitChoiceThenZeroTierThenPhysical()
    {
        var adapters = new[]
        {
            Adapter("physical", "Ethernet", "Realtek", NetworkInterfaceType.Ethernet, virtualAdapter: false),
            Adapter("zt", "ZeroTier", "ZeroTier Virtual Port", NetworkInterfaceType.Ethernet, virtualAdapter: true),
            Adapter("vpn", "VPN", "WireGuard Tunnel", NetworkInterfaceType.Tunnel, virtualAdapter: true)
        };
        var service = new NetworkAdapterService();

        Assert.Equal("zt", service.PickPreferred(adapters, "vpn", preferZeroTier: true)?.Id);
        Assert.Equal("zt", service.PickPreferred(adapters, "zt", preferZeroTier: true)?.Id);
        Assert.Equal("zt", service.PickPreferred(adapters, null, preferZeroTier: true)?.Id);
        Assert.Equal("physical", service.PickPreferred(adapters, null, preferZeroTier: false)?.Id);
        Assert.Equal("vpn", service.PickPreferred(adapters, "vpn", preferZeroTier: false)?.Id);
    }

    [Fact]
    public void ZeroTierWinsWhenPreferenceIsEnabledButFallsBackWhenAbsent()
    {
        var withoutZeroTier = new[]
        {
            Adapter("physical", "Ethernet", "Realtek", NetworkInterfaceType.Ethernet, virtualAdapter: false),
            Adapter("vpn", "VPN", "WireGuard Tunnel", NetworkInterfaceType.Tunnel, virtualAdapter: true)
        };
        var service = new NetworkAdapterService();

        Assert.Equal("physical", service.PickPreferred(withoutZeroTier, null, preferZeroTier: true)?.Id);
        Assert.Equal("vpn", service.PickPreferred(withoutZeroTier, "vpn", preferZeroTier: true)?.Id);
    }

    private static NetworkAdapterInfo Adapter(
        string id,
        string name,
        string description,
        NetworkInterfaceType type,
        bool virtualAdapter)
    {
        var classification = NetworkAdapterService.Classify(name, description, type);
        return new NetworkAdapterInfo
        {
            Id = id,
            Name = name,
            Description = description,
            InterfaceType = type,
            IsVirtual = virtualAdapter || classification.IsVirtual,
            ZeroTierConfidence = classification.ZeroTierConfidence,
            ZeroTierReason = classification.ZeroTierReason,
            PrimaryIPv4 = "10.0.0.5"
        };
    }
}
