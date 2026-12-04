using System.Globalization;
using System.Text.RegularExpressions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ModIntegration.Logging;

public sealed record ModLogEvent(DateTimeOffset? TimestampUtc, string Kind, string Message, string? PeerName);

public sealed class ModLogParseResult
{
    public IReadOnlyList<ModLogEvent> Events { get; init; } = Array.Empty<ModLogEvent>();
    public IReadOnlyList<PartyPeer> Peers { get; init; } = Array.Empty<PartyPeer>();
    public ModLogEvent? LatestConnection { get; init; }
    public string LocalRole { get; init; } = "Unknown";
    public string? LastLine { get; init; }
    public DateTimeOffset? LastLineUtc { get; init; }
    public bool PeerDepartureReported { get; init; }
}

/// <summary>
/// Best-effort parser for the log lines Sekiro Co-op actually writes
/// (crates/coop-dll/src/net.rs). The in-game overlay remains authoritative.
/// </summary>
public static partial class ModLogParser
{
    public static ModLogParseResult Parse(string? text)
    {
        var events = new List<ModLogEvent>();
        var peers = new Dictionary<string, PartyPeer>(StringComparer.OrdinalIgnoreCase);
        ModLogEvent? latestConnection = null;
        string? lastLine = null;
        DateTimeOffset? lastLineUtc = null;
        var peerDeparted = false;
        var localRole = "Unknown";

        foreach (var raw in (text ?? string.Empty).Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            lastLine = line;
            var match = LineRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }

            if (!long.TryParse(match.Groups["epoch"].Value, NumberStyles.None, CultureInfo.InvariantCulture,
                    out var seconds))
            {
                continue;
            }

            DateTimeOffset timestamp;
            try
            {
                timestamp = DateTimeOffset.FromUnixTimeSeconds(seconds);
            }
            catch (ArgumentOutOfRangeException)
            {
                continue;
            }

            lastLineUtc = timestamp;
            var message = match.Groups["message"].Value;

            if (message.StartsWith("EVENT SESSION_START", StringComparison.Ordinal))
            {
                events.Add(new ModLogEvent(timestamp, "session-start", message, null));
                peers.Clear();
                latestConnection = null;
                peerDeparted = false;
                localRole = "Unknown";
                continue;
            }

            var role = RoleRegex().Match(message);
            if (role.Success)
            {
                localRole = NormalizeRole(role.Groups["role"].Value);
            }

            var link = LinkPingRegex().Match(message);
            if (link.Success)
            {
                var linkName = Unescape(link.Groups["quoted"].Success
                    ? link.Groups["quoted"].Value
                    : link.Groups["plain"].Value);
                if (IsRealPeer(linkName) &&
                    int.TryParse(link.Groups["rtt"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var linkRtt))
                {
                    peers.TryGetValue(linkName, out var linked);
                    peers[linkName] = linked is null
                        ? new PartyPeer(linkName, "net: link", timestamp, "mod log", linkRtt)
                        : linked with { PingMs = linkRtt, SeenUtc = timestamp };
                }
            }

            var clock = ClockRttRegex().Match(message);
            if (clock.Success)
            {
                var peerName = Unescape(
                    clock.Groups["quoted"].Success ? clock.Groups["quoted"].Value : clock.Groups["plain"].Value);
                if (IsRealPeer(peerName) &&
                    int.TryParse(clock.Groups["rtt"].Value,
                        NumberStyles.Float, CultureInfo.InvariantCulture, out var rtt) &&
                    peers.TryGetValue(peerName, out var timed))
                {
                    peers[peerName] = timed with { PingMs = rtt };
                }
            }

            if (TryPeerName(message, out var name, out var kind))
            {
                var ev = new ModLogEvent(timestamp, kind, message, name);
                events.Add(ev);
                peerDeparted = false;
                if (string.Equals(kind, "connected", StringComparison.Ordinal))
                {
                    latestConnection = ev;
                    peers.TryGetValue(name, out var known);
                    peers[name] = new PartyPeer(name, "net: connected to ...", timestamp, "mod log", known?.PingMs);
                }
                else
                {
                    peers.TryGetValue(name, out var known);
                    peers[name] = new PartyPeer(name, "reported in host's world", timestamp, "mod log", known?.PingMs);
                }

                continue;
            }

            var status = ClassifyStatus(message);
            if (status is not null)
            {
                events.Add(new ModLogEvent(timestamp, status, message, null));
                if (status is "peer-quit" or "peer-silent")
                {
                    peerDeparted = true;
                }
            }
        }

        var recentPeers = peers.Values
            .OrderByDescending(p => p.SeenUtc)
            .Take(3)
            .ToList();

        return new ModLogParseResult
        {
            Events = events,
            Peers = recentPeers,
            LatestConnection = latestConnection,
            LocalRole = localRole,
            LastLine = lastLine,
            LastLineUtc = lastLineUtc,
            PeerDepartureReported = peerDeparted
        };
    }

    private static bool TryPeerName(string message, out string name, out string kind)
    {
        name = string.Empty;
        kind = string.Empty;

        var connected = ConnectedRegex().Match(message);
        if (connected.Success)
        {
            name = Unescape(connected.Groups["name"].Value);
            kind = "connected";
            return name.Length > 0 && IsRealPeer(name);
        }

        var inWorld = InWorldRegex().Match(message);
        if (inWorld.Success)
        {
            var quoted = inWorld.Groups["name"].Value;
            name = Unescape(quoted.Length >= 2 ? quoted[1..^1] : quoted);
            kind = "peer-in-world";
            return name.Length > 0 && IsRealPeer(name);
        }

        return false;
    }

    private static string? ClassifyStatus(string message)
    {
        if (message.StartsWith("net: host rejected the password", StringComparison.Ordinal))
        {
            return "rejected";
        }

        if (message.StartsWith("net: peer silent", StringComparison.Ordinal))
        {
            return "peer-silent";
        }

        if (message.StartsWith("net: peer quit", StringComparison.Ordinal))
        {
            return "peer-quit";
        }

        if (message.StartsWith("net: hosting through a Steam lobby", StringComparison.Ordinal))
        {
            return "hosting-steam";
        }

        if (message.StartsWith("net: joined a Steam lobby", StringComparison.Ordinal))
        {
            return "joining-steam";
        }

        if (message.StartsWith("net: UDP fallback failed", StringComparison.Ordinal))
        {
            return "udp-failed";
        }

        if (message.StartsWith("upnp: join code written", StringComparison.Ordinal))
        {
            return "join-code";
        }

        if (message.StartsWith("coop: UNSUPPORTED GAME VERSION", StringComparison.Ordinal))
        {
            return "unsupported-game";
        }

        return null;
    }

    private static string Unescape(string value) =>
        value.Replace("\\\"", "\"", StringComparison.Ordinal)
            .Replace("\\\\", "\\", StringComparison.Ordinal);

    private static bool IsRealPeer(string name) =>
        !string.IsNullOrWhiteSpace(name) &&
        !name.Contains("loopback", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeRole(string value)
    {
        if (value.Contains("host", StringComparison.OrdinalIgnoreCase))
        {
            return "Host";
        }

        if (value.Contains("join", StringComparison.OrdinalIgnoreCase))
        {
            return "Joiner";
        }

        return "Unknown";
    }

    [GeneratedRegex(@"^\[(?<epoch>\d+)\]\s(?<message>.*)$")]
    private static partial Regex LineRegex();

    [GeneratedRegex(@"^net: connected to ""(?<name>(?:\\.|[^""])*)"" at ")]
    private static partial Regex ConnectedRegex();

    [GeneratedRegex(@"^net: (?<name>""(?:\\.|[^""])*"") \(slot \d+\) is in the host's world too")]
    private static partial Regex InWorldRegex();

    [GeneratedRegex(@"^net: (?:UDP|Steam transport), role (?<role>[A-Za-z]+)")]
    private static partial Regex RoleRegex();

    [GeneratedRegex("^clock: peer (?:\"(?<quoted>(?:\\\\.|[^\"])*)\"|(?<plain>[^'\\s]+))'s clock is .*?link RTT (?<rtt>[0-9]+(?:\\.[0-9]+)?)")]
    private static partial Regex ClockRttRegex();

    [GeneratedRegex(@"^net: link: connected to (?:""(?<quoted>(?:\\.|[^""])*)""|(?<plain>[^\s(]+)) \([^,]+, (?<rtt>\d+) ms\)")]
    private static partial Regex LinkPingRegex();
}
