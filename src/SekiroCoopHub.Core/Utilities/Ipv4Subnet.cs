using System.Net;
using System.Net.Sockets;

namespace SekiroCoopHub.Core.Utilities;

/// <summary>
/// IPv4 broadcast arithmetic used by the launcher presence channel. Broadcast is
/// how launchers on the same ZeroTier network find each other; the mod itself has
/// no discovery protocol.
/// </summary>
public static class Ipv4Subnet
{
    /// <summary>
    /// Computes the directed broadcast address for an IPv4 address/prefix. Returns
    /// null for invalid input and for /31–/32 (no broadcast address exists).
    /// </summary>
    public static IPAddress? Broadcast(IPAddress? address, int? prefixLength)
    {
        if (address is null ||
            address.AddressFamily != AddressFamily.InterNetwork ||
            prefixLength is not (>= 0 and <= 30))
        {
            return null;
        }

        var bytes = address.GetAddressBytes();
        var value = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
        var mask = prefixLength.Value == 0 ? 0u : uint.MaxValue << (32 - prefixLength.Value);
        var broadcast = value | ~mask;
        return new IPAddress(new[]
        {
            (byte)(broadcast >> 24),
            (byte)(broadcast >> 16),
            (byte)(broadcast >> 8),
            (byte)broadcast
        });
    }

    public static IPAddress? Broadcast(string? address, int? prefixLength) =>
        IPAddress.TryParse(address, out var parsed) ? Broadcast(parsed, prefixLength) : null;

    /// <summary>True when the two addresses share the given prefix (same subnet).</summary>
    public static bool SameSubnet(IPAddress? a, IPAddress? b, int prefixLength)
    {
        if (a is null || b is null ||
            a.AddressFamily != AddressFamily.InterNetwork ||
            b.AddressFamily != AddressFamily.InterNetwork ||
            prefixLength is < 0 or > 32)
        {
            return false;
        }

        var left = ToUInt32(a.GetAddressBytes());
        var right = ToUInt32(b.GetAddressBytes());
        var mask = prefixLength == 0 ? 0u : uint.MaxValue << (32 - prefixLength);
        return (left & mask) == (right & mask);
    }

    private static uint ToUInt32(byte[] bytes) =>
        ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
}
