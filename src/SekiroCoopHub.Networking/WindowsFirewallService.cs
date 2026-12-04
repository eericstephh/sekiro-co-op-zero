using System.ComponentModel;
using System.Diagnostics;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Networking;

/// <summary>
/// Windows Firewall blocks inbound UDP on adapters that Windows classifies as
/// "Public" (common for ZeroTier). Without an allow rule one PC sees the other but
/// receives no replies, which looks like "no host is advertising". This service
/// checks for the rule and adds it once with a normal Windows elevation prompt.
/// </summary>
public sealed class WindowsFirewallService : IFirewallService
{
    private const string RuleName = "Sekiro Co-op Zero";
    private const string RulePorts = "28100,28110";

    private readonly IAppLogger _logger;
    private int _checked;

    public WindowsFirewallService(IAppLogger logger)
    {
        _logger = logger;
    }

    public async Task<FirewallRuleResult> EnsureCoopRulesAsync(CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return FirewallRuleResult.Skip("Windows Firewall rules apply only on Windows.");
        }

        if (string.Equals(
                Environment.GetEnvironmentVariable("SEKIROCOOPHUB_SKIP_FIREWALL"),
                "1",
                StringComparison.Ordinal))
        {
            return FirewallRuleResult.Skip("Firewall handling was skipped by SEKIROCOOPHUB_SKIP_FIREWALL.");
        }

        if (Interlocked.Exchange(ref _checked, 1) == 1)
        {
            return FirewallRuleResult.Skip("The firewall rule was already checked this session.");
        }

        try
        {
            if (await RuleExistsAsync(cancellationToken).ConfigureAwait(false))
            {
                _logger.Info("Firewall", $"Inbound UDP rule '{RuleName}' is already present.");
                return new FirewallRuleResult(true, false, "The inbound UDP rule already exists.");
            }

            var added = await AddRuleAsync(cancellationToken).ConfigureAwait(false);
            if (added)
            {
                _logger.Info("Firewall",
                    $"Added inbound UDP rule '{RuleName}' for ports {RulePorts} on all profiles.");
                return new FirewallRuleResult(true, true,
                    $"Allowed inbound UDP {RulePorts} through Windows Firewall.");
            }

            _logger.Warn("Firewall",
                $"No inbound UDP rule '{RuleName}' exists. If peers cannot see each other, allow SekiroCoopHub through Windows Firewall on Private and Public networks.");
            return new FirewallRuleResult(false, false,
                "Windows Firewall approval was cancelled or unavailable.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warn("Firewall", $"Could not ensure the firewall rule: {ex.Message}");
            return new FirewallRuleResult(false, false, $"Could not check the firewall rule: {ex.Message}");
        }
    }

    private static async Task<bool> RuleExistsAsync(CancellationToken cancellationToken)
    {
        using var process = StartNetsh($"advfirewall firewall show rule name=\"{RuleName}\"", elevated: false);
        if (process is null)
        {
            return false;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        return process.ExitCode == 0;
    }

    private static async Task<bool> AddRuleAsync(CancellationToken cancellationToken)
    {
        var arguments =
            $"advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow " +
            $"protocol=UDP localport={RulePorts} profile=any enable=yes";
        using var process = StartNetsh(arguments, elevated: true);
        if (process is null)
        {
            return false;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        return process.ExitCode == 0;
    }

    private static Process? StartNetsh(string arguments, bool elevated)
    {
        var info = new ProcessStartInfo("netsh", arguments)
        {
            UseShellExecute = elevated,
            CreateNoWindow = !elevated,
            WindowStyle = ProcessWindowStyle.Hidden
        };

        if (elevated)
        {
            // One UAC prompt, like starting the ZeroTier service. Declining is safe:
            // the launcher still runs, only inbound datagrams stay blocked.
            info.Verb = "runas";
        }
        else
        {
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
        }

        try
        {
            return Process.Start(info);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
