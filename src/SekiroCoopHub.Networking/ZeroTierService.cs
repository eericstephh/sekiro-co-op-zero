using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Networking;

/// <summary>
/// Reads and controls the local ZeroTier One client. Status is read without
/// elevation; only starting the Windows service needs an administrator prompt,
/// which the user sees and can cancel.
/// </summary>
public sealed class ZeroTierService : IZeroTierService
{
    public const string ServiceName = "ZeroTierOneService";
    public const string DownloadUrl = "https://www.zerotier.com/download/";

    private static readonly string[] InstallCandidates =
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "ZeroTier", "One", "zerotier_desktop_ui.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "ZeroTier", "One", "zerotier_desktop_ui.exe")
    };

    private static readonly Regex NetworkIdPattern = new(
        @"\[([0-9a-fA-F]{16})\]", RegexOptions.CultureInvariant);

    private readonly INetworkAdapterService _adapters;
    private readonly IAppLogger _logger;

    public ZeroTierService(INetworkAdapterService adapters, IAppLogger logger)
    {
        _adapters = adapters;
        _logger = logger;
    }

    public async Task<ZeroTierStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var installPath = FindInstallPath();
        var serviceState = await QueryServiceStateAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<NetworkAdapterInfo> adapters;
        try
        {
            adapters = await _adapters.GetAdaptersAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warn("ZeroTier", "Could not enumerate adapters while reading ZeroTier status.", ex);
            adapters = Array.Empty<NetworkAdapterInfo>();
        }

        var zeroTier = adapters
            .Where(a => a.IsZeroTier && a.HasUsableIpv4)
            .OrderByDescending(a => a.ZeroTierConfidence)
            .ThenByDescending(a => a.IsOperational)
            .FirstOrDefault();
        var networkId = ParseNetworkId(FindZeroTierAdapterName(adapters));
        var online = zeroTier is not null;
        var installed = installPath is not null || serviceState != ZeroTierServiceState.NotInstalled || zeroTier is not null;

        var detail = !installed
            ? "ZeroTier One is not installed. Install it, join the co-op network, then refresh."
            : serviceState == ZeroTierServiceState.Stopped
                ? "The ZeroTier One service is stopped. Connect starts it; Windows asks for administrator approval."
                : online
                    ? $"ZeroTier is online{(string.IsNullOrWhiteSpace(networkId) ? string.Empty : $" on network {networkId}")} " +
                      $"with address {zeroTier!.PrimaryIPv4}. No port forwarding is needed."
                    : serviceState == ZeroTierServiceState.Running
                        ? "ZeroTier is running but this PC has no network address. Open ZeroTier and join the co-op network."
                        : "The ZeroTier service state could not be read. Open ZeroTier and check that it is running.";

        _logger.Info(
            "ZeroTier",
            $"Status: installed={installed}, service={serviceState}, online={online}, " +
            $"address={zeroTier?.PrimaryIPv4 ?? "none"}, network={networkId ?? "none"}.");

        return new ZeroTierStatus
        {
            IsInstalled = installed,
            ServiceState = serviceState,
            IsOnline = online,
            NetworkId = networkId,
            Address = zeroTier?.PrimaryIPv4,
            AdapterName = zeroTier?.DisplayName,
            InstallPath = installPath,
            Detail = detail
        };
    }

    public async Task<ZeroTierActionResult> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
        if (!status.IsInstalled)
        {
            return ZeroTierActionResult.Fail(
                "ZeroTier One is not installed. Install it first, then connect again.", status);
        }

        if (status.IsOnline)
        {
            return new ZeroTierActionResult(true, "ZeroTier is already online.", status);
        }

        if (status.ServiceState != ZeroTierServiceState.Running)
        {
            var started = await TryStartServiceAsync(cancellationToken).ConfigureAwait(false);
            if (!started.Success)
            {
                return ZeroTierActionResult.Fail(started.Message, status);
            }

            // The service needs a moment before the virtual port gets its address.
            for (var attempt = 0; attempt < 6; attempt++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(750), cancellationToken).ConfigureAwait(false);
                status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
                if (status.IsOnline)
                {
                    return new ZeroTierActionResult(
                        true,
                        $"ZeroTier started and is online with address {status.Address}.", status);
                }
            }

            if (status.ServiceState == ZeroTierServiceState.Running)
            {
                OpenControlPanel();
                return ZeroTierActionResult.Fail(
                    "The ZeroTier service is running, but this PC has no network address yet. " +
                    "The ZeroTier window was opened: join the co-op network there, then press Refresh.", status);
            }

            return ZeroTierActionResult.Fail(
                "The ZeroTier service did not come online. Open ZeroTier and check it manually.", status);
        }

        // Service is running but there is no address: the user must join/authorize a network.
        var opened = OpenControlPanel();
        return ZeroTierActionResult.Fail(
            opened
                ? "ZeroTier is running but not connected to a network. Join the co-op network in the ZeroTier window, then refresh."
                : "ZeroTier is running but not connected to a network. Open ZeroTier, join the co-op network, then refresh.",
            status);
    }

    public Task<ZeroTierActionResult> OpenControlPanelAsync()
    {
        var opened = OpenControlPanel();
        return Task.FromResult(opened
            ? new ZeroTierActionResult(true, "Opened the ZeroTier window.")
            : new ZeroTierActionResult(
                false,
                "The ZeroTier window was not found. Install ZeroTier One from zerotier.com, then refresh."));
    }

    private bool OpenControlPanel()
    {
        var path = FindInstallPath();
        try
        {
            if (path is not null)
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                return true;
            }

            Process.Start(new ProcessStartInfo(DownloadUrl) { UseShellExecute = true });
            return false;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            _logger.Warn("ZeroTier", "Could not open the ZeroTier window.", ex);
            return false;
        }
    }

    private async Task<ZeroTierActionResult> TryStartServiceAsync(CancellationToken cancellationToken)
    {
        try
        {
            var isAdmin = IsAdministrator();
            var info = new ProcessStartInfo("sc.exe", $"start {ServiceName}")
            {
                UseShellExecute = !isAdmin,
                CreateNoWindow = true,
                RedirectStandardOutput = false,
                RedirectStandardError = false
            };
            if (!isAdmin)
            {
                // This is the only elevation in the app: the user sees the Windows
                // prompt and can refuse it.
                info.Verb = "runas";
            }

            using var process = Process.Start(info);
            if (process is null)
            {
                return ZeroTierActionResult.Fail("Windows did not start the service command.");
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            if (process.ExitCode == 0)
            {
                return new ZeroTierActionResult(true, "The ZeroTier service was started.");
            }

            return ZeroTierActionResult.Fail(
                "Windows could not start the ZeroTier service. Open ZeroTier manually or restart Windows.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return ZeroTierActionResult.Fail("Starting the ZeroTier service timed out.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return ZeroTierActionResult.Fail(
                "Administrator approval was cancelled. ZeroTier stays offline until the service is started.");
        }
        catch (Exception ex)
        {
            _logger.Warn("ZeroTier", "Could not start the ZeroTier service.", ex);
            return ZeroTierActionResult.Fail($"Could not start ZeroTier: {ex.Message}");
        }
    }

    private Task<ZeroTierServiceState> QueryServiceStateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(QueryServiceStateNative());
    }

    /// <summary>
    /// Reads the service state through the Windows service API instead of parsing
    /// localized `sc.exe` text, so it works on non-English Windows installs.
    /// </summary>
    private static ZeroTierServiceState QueryServiceStateNative()
    {
        if (!OperatingSystem.IsWindows())
        {
            return ZeroTierServiceState.Unknown;
        }

        IntPtr manager = IntPtr.Zero;
        IntPtr service = IntPtr.Zero;
        try
        {
            manager = OpenSCManager(null, null, ScManagerConnect);
            if (manager == IntPtr.Zero)
            {
                return ZeroTierServiceState.Unknown;
            }

            service = OpenService(manager, ServiceName, ServiceQueryStatus);
            if (service == IntPtr.Zero)
            {
                return Marshal.GetLastWin32Error() == ErrorServiceDoesNotExist
                    ? ZeroTierServiceState.NotInstalled
                    : ZeroTierServiceState.Unknown;
            }

            if (!QueryServiceStatus(service, out var status))
            {
                return ZeroTierServiceState.Unknown;
            }

            return status.CurrentState switch
            {
                ServiceStopped => ZeroTierServiceState.Stopped,
                ServiceRunning => ZeroTierServiceState.Running,
                _ => ZeroTierServiceState.Unknown
            };
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return ZeroTierServiceState.Unknown;
        }
        finally
        {
            if (service != IntPtr.Zero)
            {
                CloseServiceHandle(service);
            }

            if (manager != IntPtr.Zero)
            {
                CloseServiceHandle(manager);
            }
        }
    }

    private static string? FindZeroTierAdapterName(IReadOnlyList<NetworkAdapterInfo> adapters) =>
        adapters.FirstOrDefault(a => a.IsZeroTier)?.DisplayName;

    public static string? FindInstallPath()
    {
        foreach (var candidate in InstallCandidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Maps `sc query` STATE codes to the states the UI understands.</summary>
    public static ZeroTierServiceState ParseServiceState(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return ZeroTierServiceState.Unknown;
        }

        if (output.Contains("1060", StringComparison.Ordinal) ||
            output.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
        {
            return ZeroTierServiceState.NotInstalled;
        }

        var match = Regex.Match(output, @"STATE\s*:\s*(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out var code))
        {
            return ZeroTierServiceState.Unknown;
        }

        return code switch
        {
            1 => ZeroTierServiceState.Stopped,       // STOPPED
            4 => ZeroTierServiceState.Running,       // RUNNING
            2 or 3 => ZeroTierServiceState.Unknown,  // START/STOP pending
            _ => ZeroTierServiceState.Unknown
        };
    }

    /// <summary>ZeroTier encodes the joined network id in the adapter name: "ZeroTier One [id]".</summary>
    public static string? ParseNetworkId(string? adapterName)
    {
        if (string.IsNullOrWhiteSpace(adapterName))
        {
            return null;
        }

        var match = NetworkIdPattern.Match(adapterName);
        return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
    }

    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;
    private const int ErrorServiceDoesNotExist = 1060;
    private const uint ServiceStopped = 1;
    private const uint ServiceRunning = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint ServiceType;
        public uint CurrentState;
        public uint ControlsAccepted;
        public uint Win32ExitCode;
        public uint ServiceSpecificExitCode;
        public uint CheckPoint;
        public uint WaitHint;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManager(string? machineName, string? databaseName, uint access);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenService(IntPtr manager, string serviceName, uint access);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(IntPtr service, out ServiceStatus status);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr handle);

    private static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
