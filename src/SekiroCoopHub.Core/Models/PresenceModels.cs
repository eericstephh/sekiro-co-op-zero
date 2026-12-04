namespace SekiroCoopHub.Core.Models;

/// <summary>
/// What a launcher on the same ZeroTier network is doing right now. The role is
/// advisory: the in-game overlay still owns the real session.
/// </summary>
public enum PresenceRole
{
    Idle,
    Host,
    Joiner
}

/// <summary>
/// One launcher seen on the local ZeroTier broadcast domain. This is launcher
/// presence, not a mod-reported player: a host announcement means "a launcher on
/// this network prepared a host session", not "the mod confirmed a connection".
/// </summary>
public sealed class PresencePeer
{
    public string PeerId { get; init; } = string.Empty;
    public string PlayerName { get; init; } = string.Empty;
    public PresenceRole Role { get; init; }
    public string Address { get; init; } = string.Empty;
    public string? HostAddress { get; init; }
    public int HostPort { get; init; }
    public int MaxPlayers { get; init; } = LauncherSettings.DefaultMaxPlayers;
    public bool PasswordRequired { get; init; }
    public bool InGame { get; init; }
    public string LauncherVersion { get; init; } = string.Empty;
    public string GameBuild { get; init; } = string.Empty;
    public DateTimeOffset LastSeenUtc { get; init; }
    public bool IsSelf { get; init; }

    public bool IsHost => Role == PresenceRole.Host && !string.IsNullOrWhiteSpace(HostAddress);

    public string DisplayName => string.IsNullOrWhiteSpace(PlayerName) ? "Unnamed traveler" : PlayerName;

    public string AddressLabel => string.IsNullOrWhiteSpace(HostAddress)
        ? (string.IsNullOrWhiteSpace(Address) ? "address unknown" : Address)
        : $"{HostAddress}:{HostPort}";

    public string RoleLabel => Role switch
    {
        PresenceRole.Host => IsSelf ? "You - host" : "Host",
        PresenceRole.Joiner => IsSelf ? "You - joiner" : "Joiner",
        _ => IsSelf ? "You - online" : "Online"
    };

    public string StateLabel => IsHost
        ? InGame
            ? "Hosting now"
            : "Host ready - waiting in the launcher"
        : Role == PresenceRole.Joiner
            ? InGame
                ? "In a session"
                : "Joining"
            : "Online - not hosting";
}

/// <summary>
/// Immutable view of the discovery channel at one moment. Peers older than the
/// timeout are already removed; the list never invents players.
/// </summary>
public sealed class PresenceSnapshot
{
    public bool Listening { get; init; }
    public string? ListenError { get; init; }
    public string? LocalAddress { get; init; }
    public int Port { get; init; } = PresenceDefaults.Port;
    public PresenceRole LocalRole { get; init; }
    public IReadOnlyList<PresencePeer> Peers { get; init; } = Array.Empty<PresencePeer>();
    public DateTimeOffset UpdatedUtc { get; init; } = DateTimeOffset.UtcNow;

    public IReadOnlyList<PresencePeer> Hosts =>
        Peers.Where(p => p.IsHost && !p.IsSelf).OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

    public IReadOnlyList<PresencePeer> Others =>
        Peers.Where(p => !p.IsSelf).OrderByDescending(p => p.Role == PresenceRole.Host)
            .ThenBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

    public int OnlineCount => Peers.Count;

    public string Summary
    {
        get
        {
            if (!Listening)
            {
                return ListenError ?? "Presence channel is stopped.";
            }

            var hosts = Hosts.Count;
            var others = Peers.Count(p => !p.IsSelf);
            if (hosts == 0)
            {
                return others == 0
                    ? "You are online on this network; no other launcher is visible yet."
                    : $"{others} other launcher(s) online; no host is advertising.";
            }

            return $"{hosts} host(s) advertising; {others} other launcher(s) online.";
        }
    }
}

/// <summary>
/// This launcher's own announcement. A host sets Role=Host and publishes its
/// ZeroTier address so other players can join without typing an IP.
/// </summary>
public sealed class PresenceSelfState
{
    public string PeerId { get; init; } = string.Empty;
    public string PlayerName { get; init; } = string.Empty;
    public PresenceRole Role { get; init; }
    public string? HostAddress { get; init; }
    public int HostPort { get; init; } = LauncherSettings.DefaultUdpPort;
    public int MaxPlayers { get; init; } = LauncherSettings.DefaultMaxPlayers;
    public bool PasswordRequired { get; init; }
    public bool InGame { get; init; }
    public string LauncherVersion { get; init; } = string.Empty;
    public string GameBuild { get; init; } = string.Empty;
}

public static class PresenceDefaults
{
    /// <summary>
    /// Dedicated launcher-presence port. It is deliberately separate from the
    /// mod's UDP port (28100) so discovery traffic never looks like game traffic.
    /// </summary>
    public const int Port = 28110;

    public const int ProtocolVersion = 1;
    public const string MessageKind = "sekiro-coop-hub-presence";
}

/// <summary>Wire message exchanged between launchers. Never trusted as game state.</summary>
public sealed class PresenceAnnouncement
{
    public int Version { get; init; } = PresenceDefaults.ProtocolVersion;
    public string Kind { get; init; } = PresenceDefaults.MessageKind;
    public string PeerId { get; init; } = string.Empty;
    public string PlayerName { get; init; } = string.Empty;
    public string Role { get; init; } = "idle";
    public string Address { get; init; } = string.Empty;
    public string? HostAddress { get; init; }
    public int HostPort { get; init; } = LauncherSettings.DefaultUdpPort;
    public int MaxPlayers { get; init; } = LauncherSettings.DefaultMaxPlayers;
    public bool PasswordRequired { get; init; }
    public bool InGame { get; init; }
    public string LauncherVersion { get; init; } = string.Empty;
    public string GameBuild { get; init; } = string.Empty;

    public bool IsValid =>
        Version == PresenceDefaults.ProtocolVersion &&
        string.Equals(Kind, PresenceDefaults.MessageKind, StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(PeerId) &&
        IsValidRole(Role);

    public static PresenceAnnouncement FromSelf(PresenceSelfState self, string address) => new()
    {
        Version = PresenceDefaults.ProtocolVersion,
        Kind = PresenceDefaults.MessageKind,
        PeerId = self.PeerId,
        PlayerName = self.PlayerName,
        Role = self.Role switch
        {
            PresenceRole.Host => "host",
            PresenceRole.Joiner => "joiner",
            _ => "idle"
        },
        Address = address,
        HostAddress = self.Role == PresenceRole.Host ? self.HostAddress : null,
        HostPort = self.HostPort,
        MaxPlayers = self.MaxPlayers,
        PasswordRequired = self.PasswordRequired,
        InGame = self.InGame,
        LauncherVersion = self.LauncherVersion,
        GameBuild = self.GameBuild
    };

    public PresenceRole ParsedRole => Role switch
    {
        "host" => PresenceRole.Host,
        "joiner" => PresenceRole.Joiner,
        _ => PresenceRole.Idle
    };

    public PresencePeer ToPeer(DateTimeOffset seenUtc, bool isSelf = false) => new()
    {
        PeerId = PeerId,
        PlayerName = PlayerName,
        Role = ParsedRole,
        Address = Address,
        HostAddress = HostAddress,
        HostPort = HostPort,
        MaxPlayers = MaxPlayers,
        PasswordRequired = PasswordRequired,
        InGame = InGame,
        LauncherVersion = LauncherVersion,
        GameBuild = GameBuild,
        LastSeenUtc = seenUtc,
        IsSelf = isSelf
    };

    private static bool IsValidRole(string role) =>
        role is "idle" or "host" or "joiner";
}
