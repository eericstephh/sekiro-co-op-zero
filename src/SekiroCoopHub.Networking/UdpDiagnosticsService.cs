using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Networking;

public sealed class UdpDiagnosticsService : IUdpDiagnosticsService
{
    private static readonly byte[] ProbePayload = "SCH1"u8.ToArray();

    public Task<UdpDiagnosticResult> TestLocalBindingAsync(
        int port,
        string? bindAddress,
        CancellationToken cancellationToken = default)
    {
        var steps = new List<DiagnosticStep>();
        if (port is < 0 or > 65535)
        {
            return Task.FromResult(new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Failed,
                Summary = "The UDP port must be between 0 and 65535.",
                Steps = new[] { new DiagnosticStep("Port value", DiagnosticStatus.Failed, "Invalid port.") }
            });
        }

        IPAddress address;
        if (string.IsNullOrWhiteSpace(bindAddress))
        {
            address = IPAddress.Any;
        }
        else if (!IPAddress.TryParse(bindAddress.Trim(), out address!))
        {
            return Task.FromResult(new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Failed,
                Summary = "The selected bind address is not a valid IP literal.",
                Steps = new[] { new DiagnosticStep("Bind address", DiagnosticStatus.Failed, bindAddress!) }
            });
        }

        var localAddresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(a => a.Address))
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(a) &&
                        !a.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            .Select(a => a.ToString())
            .Distinct()
            .ToList();
        steps.Add(new DiagnosticStep("Local IPv4 interfaces", DiagnosticStatus.Passed,
            localAddresses.Count == 0 ? "No non-loopback IPv4 address was found." : string.Join(", ", localAddresses)));

        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.ExclusiveAddressUse = true;
            socket.Bind(new IPEndPoint(address, port));
            steps.Add(new DiagnosticStep("Exclusive UDP bind", DiagnosticStatus.Passed,
                $"Bound {address}:{(socket.LocalEndPoint is IPEndPoint ep ? ep.Port : port)} successfully."));
            steps.Add(new DiagnosticStep("Router / firewall", DiagnosticStatus.Warning,
                "Not tested. A successful local bind does not prove that UPnP, port forwarding, or an inbound firewall rule works."));
            return Task.FromResult(new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Passed,
                Summary = $"UDP port {port} can be bound locally. The mod can open it when hosting; remote reachability is still untested.",
                Steps = steps
            });
        }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            steps.Add(new DiagnosticStep("Exclusive UDP bind", DiagnosticStatus.Warning,
                $"Port {port} is already in use. This may be Sekiro Co-op already hosting, or another application."));
            steps.Add(new DiagnosticStep("Router / firewall", DiagnosticStatus.Warning,
                "Not tested. Do not assume the existing listener is the mod or that it is reachable from outside this PC."));
            return Task.FromResult(new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Warning,
                Summary = $"UDP port {port} is already in use. Determine which process owns it before hosting.",
                Steps = steps
            });
        }
        catch (Exception ex) when (ex is SocketException or UnauthorizedAccessException)
        {
            steps.Add(new DiagnosticStep("Exclusive UDP bind", DiagnosticStatus.Failed,
                $"{ex.GetType().Name}: {ex.Message}"));
            return Task.FromResult(new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Failed,
                Summary = $"The local UDP bind test failed: {ex.Message}",
                Steps = steps
            });
        }
    }

    public async Task<UdpDiagnosticResult> ProbeAsync(
        string host,
        int port,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var steps = new List<DiagnosticStep>();
        var parsed = EndpointParser.Parse(host, port == 0 ? LauncherSettings.DefaultUdpPort : port);
        if (!parsed.IsValid || parsed.Endpoint is null)
        {
            return new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Failed,
                Summary = parsed.Error ?? "The host endpoint is invalid.",
                Endpoint = host,
                Steps = new[] { new DiagnosticStep("Endpoint", DiagnosticStatus.Failed, parsed.Error ?? "Invalid endpoint.") }
            };
        }

        var endpoint = parsed.Endpoint;
        steps.Add(new DiagnosticStep("Endpoint", DiagnosticStatus.Passed, EndpointParser.Format(endpoint)));

        using var socket = new Socket(endpoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Connect(endpoint);
            var local = socket.LocalEndPoint as IPEndPoint;
            steps.Add(new DiagnosticStep("Local route", DiagnosticStatus.Passed,
                local is null ? "The OS assigned a local UDP endpoint." : $"Local endpoint {local.Address}:{local.Port}."));
        }
        catch (SocketException ex)
        {
            steps.Add(new DiagnosticStep("Local route", DiagnosticStatus.Failed,
                $"{ex.SocketErrorCode}: {ex.Message}"));
            return new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Failed,
                Summary = $"The OS could not route a UDP packet to {EndpointParser.Format(endpoint)}: {ex.Message}",
                Endpoint = EndpointParser.Format(endpoint),
                Steps = steps
            };
        }

        try
        {
            var sent = await socket.SendAsync(ProbePayload, SocketFlags.None, cancellationToken).ConfigureAwait(false);
            steps.Add(new DiagnosticStep("Send probe", DiagnosticStatus.Passed,
                $"Sent {sent} byte(s). This proves only that the local OS accepted the datagram."));
        }
        catch (SocketException ex)
        {
            steps.Add(new DiagnosticStep("Send probe", DiagnosticStatus.Failed,
                $"{ex.SocketErrorCode}: {ex.Message}"));
            return new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Failed,
                Summary = $"The UDP probe could not be sent: {ex.Message}",
                Endpoint = EndpointParser.Format(endpoint),
                Steps = steps
            };
        }

        var buffer = new byte[2048];
        using var timeoutSource = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        try
        {
            var received = await socket.ReceiveAsync(buffer, SocketFlags.None, linked.Token).ConfigureAwait(false);
            steps.Add(new DiagnosticStep("Response", DiagnosticStatus.Passed,
                $"Received {received} byte(s) back from {EndpointParser.Format(endpoint)}."));
            return new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Passed,
                Summary = "The endpoint sent a UDP datagram back. This does not prove Sekiro Co-op accepted a session; use the in-game overlay for that.",
                Endpoint = EndpointParser.Format(endpoint),
                Steps = steps
            };
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            steps.Add(new DiagnosticStep("Response", DiagnosticStatus.Inconclusive,
                $"No datagram arrived within {timeout.TotalSeconds:0.#} s."));
            steps.Add(new DiagnosticStep("Interpretation", DiagnosticStatus.Warning,
                "Sekiro Co-op may ignore unknown datagrams, and routers may drop unsolicited UDP. No response does not prove the host is offline."));
            return new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Inconclusive,
                Summary = "Probe sent, but no response arrived. This test is inconclusive, not a failed connection.",
                Endpoint = EndpointParser.Format(endpoint),
                Steps = steps
            };
        }
        catch (SocketException ex)
        {
            steps.Add(new DiagnosticStep("Response", DiagnosticStatus.Failed,
                $"{ex.SocketErrorCode}: {ex.Message}"));
            return new UdpDiagnosticResult
            {
                Status = DiagnosticStatus.Failed,
                Summary = $"The UDP probe failed after sending: {ex.Message}",
                Endpoint = EndpointParser.Format(endpoint),
                Steps = steps
            };
        }
    }
}
