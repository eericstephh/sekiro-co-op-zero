namespace SekiroCoopHub.Core.Models;

/// <summary>
/// Outcome of making sure Windows Firewall lets the launcher's discovery port and
/// the mod's game port receive datagrams. ZeroTier adapters are often classified
/// as "Public", where Windows blocks inbound traffic until a rule exists.
/// </summary>
public sealed record FirewallRuleResult(
    bool RulesPresent,
    bool Changed,
    string Detail)
{
    public static FirewallRuleResult Skip(string detail) => new(false, false, detail);
}
