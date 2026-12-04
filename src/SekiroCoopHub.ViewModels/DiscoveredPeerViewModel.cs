using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

/// <summary>
/// Presentation wrapper for one launcher discovered on the ZeroTier network. It
/// mirrors the announcement exactly; no game-state guess is added.
/// </summary>
public sealed class DiscoveredPeerViewModel
{
    public DiscoveredPeerViewModel(PresencePeer peer)
    {
        Peer = peer;
    }

    public PresencePeer Peer { get; }

    public string Name => Peer.DisplayName;
    public string RoleLabel => Peer.RoleLabel;
    public string StateLabel => Peer.StateLabel;
    public string AddressLabel => Peer.AddressLabel;
    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
    public bool IsHost => Peer.IsHost;
    public bool IsSelf => Peer.IsSelf;
    public bool CanJoin => Peer.IsHost && !Peer.IsSelf;
    public string Badge => IsSelf ? "YOU" : IsHost ? "HOST" : Peer.Role == PresenceRole.Joiner ? "JOINER" : "ONLINE";

    public string PasswordLabel => Peer.PasswordRequired ? "Password required" : "No password shared in advance";

    public StatusTone Tone => IsHost
        ? StatusTone.Success
        : Peer.Role == PresenceRole.Joiner
            ? StatusTone.Working
            : StatusTone.Neutral;

    public string Detail => IsHost
        ? $"{AddressLabel} · {Peer.MaxPlayers} player target · {PasswordLabel}"
        : $"{AddressLabel} · {Peer.StateLabel}";
}
