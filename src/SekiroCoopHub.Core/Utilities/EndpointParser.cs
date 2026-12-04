using System.Globalization;
using System.Net;
using System.Net.Sockets;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Core.Utilities;

/// <summary>
/// Sekiro Co-op parses udp_host_address with Rust's SocketAddr/IpAddr parser, so the value
/// must be an IP literal (IPv4 or IPv6), optionally followed by a port. Host names are not
/// accepted by the mod and are rejected here as well.
/// </summary>
public static class EndpointParser
{
    public static EndpointValidation Parse(string? text, int defaultPort = LauncherSettings.DefaultUdpPort)
    {
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return EndpointValidation.Invalid("Enter the host's IPv4 address, optionally followed by a UDP port.");
        }

        if (value.Contains("://", StringComparison.Ordinal))
        {
            return EndpointValidation.Invalid("Enter an IP address, not a URL.");
        }

        if (defaultPort is < 1 or > 65535)
        {
            return EndpointValidation.Invalid("The default port must be between 1 and 65535.");
        }

        if (IPAddress.TryParse(value, out var bareAddress))
        {
            return Build(bareAddress, defaultPort);
        }

        string addressPart;
        string portPart;
        if (value.StartsWith("[", StringComparison.Ordinal))
        {
            var close = value.IndexOf(']');
            if (close < 0)
            {
                return EndpointValidation.Invalid("The IPv6 address is missing its closing bracket.");
            }

            addressPart = value[1..close];
            var rest = value[(close + 1)..];
            if (rest.Length == 0)
            {
                portPart = string.Empty;
            }
            else if (rest.StartsWith(":", StringComparison.Ordinal))
            {
                portPart = rest[1..];
            }
            else
            {
                return EndpointValidation.Invalid("Unexpected characters after the IPv6 address.");
            }
        }
        else
        {
            var lastColon = value.LastIndexOf(':');
            if (lastColon <= 0)
            {
                return EndpointValidation.Invalid("Enter an IP address, optionally followed by :port.");
            }

            addressPart = value[..lastColon];
            portPart = value[(lastColon + 1)..];

            if (addressPart.Contains(':', StringComparison.Ordinal))
            {
                return EndpointValidation.Invalid("Put IPv6 addresses in brackets, for example [::1]:28100.");
            }
        }

        if (!IPAddress.TryParse(addressPart, out var address))
        {
            return EndpointValidation.Invalid(
                "Sekiro Co-op accepts IP addresses only. Host names such as example.com are not supported by the mod.");
        }

        var port = defaultPort;
        if (portPart.Length > 0 &&
            (!int.TryParse(portPart, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
        {
            return EndpointValidation.Invalid("The UDP port must be a number between 1 and 65535.");
        }

        return Build(address, port);
    }

    public static string Format(IPAddress address, int port)
    {
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? $"[{address}]:{port}"
            : $"{address}:{port}";
    }

    public static string Format(IPEndPoint endpoint) => Format(endpoint.Address, endpoint.Port);

    private static EndpointValidation Build(IPAddress address, int port)
    {
        if (port is < 1024 or > 65535)
        {
            return EndpointValidation.Invalid(
                "Sekiro Co-op clamps udp_port to the range 1024-65535. Choose a port in that range.");
        }

        var endpoint = new IPEndPoint(address, port);
        return new EndpointValidation
        {
            IsValid = true,
            Endpoint = endpoint,
            Normalized = Format(endpoint)
        };
    }
}
