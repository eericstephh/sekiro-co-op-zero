using SekiroCoopHub.Core.Models;
using SekiroCoopHub.ModIntegration.Logging;

namespace SekiroCoopHub.Tests;

public sealed class ModLogParserTests
{
    [Fact]
    public void ParsesConnectedAndInWorldPeersFromRealLogShape()
    {
        const string log = """
            [1764000000] coop: mod loaded
            [1764000001] net: connected to "Ashina" at 192.168.1.20:28100
            [1764000002] net: "Ashina" (slot 1) is in the host's world too
            """;

        var result = ModLogParser.Parse(log);

        Assert.NotNull(result.LatestConnection);
        Assert.Equal("Ashina", result.LatestConnection!.PeerName);
        Assert.Single(result.Peers);
        Assert.Equal("Ashina", result.Peers[0].Name);
        Assert.Equal("connected", result.LatestConnection.Kind);
        Assert.NotNull(result.LastLineUtc);
    }

    [Fact]
    public void SessionStartClearsPreviousPeers()
    {
        const string log = """
            [1764000001] net: connected to "Wolf" at 10.0.0.2:28100
            [1764000005] EVENT SESSION_START
            [1764000006] net: host rejected the password
            """;

        var result = ModLogParser.Parse(log);

        Assert.Empty(result.Peers);
        Assert.Null(result.LatestConnection);
        Assert.Contains(result.Events, e => e.Kind == "session-start");
        Assert.Contains(result.Events, e => e.Kind == "rejected");
    }

    [Fact]
    public void UnparsableLinesStillBecomeLastLineButNeverFabricatePeers()
    {
        var result = ModLogParser.Parse("not a log line\nsecond line");

        Assert.Null(result.LatestConnection);
        Assert.Empty(result.Peers);
        Assert.Equal("second line", result.LastLine);
        Assert.Null(result.LastLineUtc);
    }

    [Fact]
    public void ParsesLocalRoleAndPeerPingFromModLog()
    {
        const string log = """
            [1764000000] net: UDP, role Host (Auto)
            [1764000001] net: connected to "Ashina" at 192.168.1.20:28100
            [1764000002] clock: peer "Ashina"'s clock is +12 ms (link RTT 37 ms, estimate +-4 ms)
            """;

        var result = ModLogParser.Parse(log);

        Assert.Equal("Host", result.LocalRole);
        Assert.Equal(37, Assert.Single(result.Peers).PingMs);
    }

    [Fact]
    public void ParsesLinkPingAndIgnoresLoopbackTestPeer()
    {
        const string log = """
            [1764000000] net: UDP, role Host (Auto)
            [1764000001] net: link: connected to loopback-echo (UDP, 24 ms)
            [1764000002] net: connected to "Ashina" at 192.168.1.20:28100
            [1764000003] net: link: connected to Ashina (UDP, 41 ms)
            """;

        var result = ModLogParser.Parse(log);

        Assert.Equal("Host", result.LocalRole);
        var peer = Assert.Single(result.Peers);
        Assert.Equal("Ashina", peer.Name);
        Assert.Equal(41, peer.PingMs);
    }

    [Fact]
    public void ParsesJoinerRoleAndIgnoresClockWithoutKnownPeer()
    {
        const string log = """
            [1764000000] net: Steam transport, role Joiner
            [1764000001] clock: peer "Ghost"'s clock is +1 ms (link RTT 9 ms, estimate +-1 ms)
            """;

        var result = ModLogParser.Parse(log);

        Assert.Equal("Joiner", result.LocalRole);
        Assert.Empty(result.Peers);
    }

    [Fact]
    public void SnapshotReportsNoVerifiedConnectionWithoutPeerEvidence()
    {
        var snapshot = new SessionSnapshot { LastLogLine = "net: hosting through a Steam lobby" };
        Assert.False(snapshot.HasVerifiedConnection);
        Assert.Contains("in-game overlay is authoritative", snapshot.VerificationNote, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SnapshotReportsVerifiedConnectionOnlyWithPeerEvidence()
    {
        var snapshot = new SessionSnapshot
        {
            LatestConnection = new PartyPeer("Ashina", "net: connected to ...", DateTimeOffset.UtcNow, "mod log")
        };
        Assert.True(snapshot.HasVerifiedConnection);
    }
}
