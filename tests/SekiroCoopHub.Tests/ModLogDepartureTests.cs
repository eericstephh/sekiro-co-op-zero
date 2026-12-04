using SekiroCoopHub.Core.Models;
using SekiroCoopHub.ModIntegration.Logging;

namespace SekiroCoopHub.Tests;

public sealed class ModLogDepartureTests
{
    [Fact]
    public void PeerQuitSetsDepartureFlagWithoutInventingAName()
    {
        const string log = """
            [1764000001] net: connected to "Ashina" at 10.0.0.2:28100
            [1764000002] net: peer quit
            """;

        var result = ModLogParser.Parse(log);

        Assert.True(result.PeerDepartureReported);
        Assert.Single(result.Peers);
        Assert.Contains(result.Events, e => e.Kind == "peer-quit");
    }

    [Fact]
    public void PeerSilentAlsoCountsAsDeparture()
    {
        var result = ModLogParser.Parse("[1764000002] net: peer silent\n");

        Assert.True(result.PeerDepartureReported);
        Assert.Empty(result.Peers);
    }

    [Fact]
    public void NewPeerEventClearsTheDepartureFlag()
    {
        const string log = """
            [1764000002] net: peer quit
            [1764000003] net: connected to "Ashina" at 10.0.0.2:28100
            """;

        var result = ModLogParser.Parse(log);

        Assert.False(result.PeerDepartureReported);
        Assert.Single(result.Peers);
    }

    [Fact]
    public void SessionStartClearsTheDepartureFlagAndPeers()
    {
        const string log = """
            [1764000002] net: peer quit
            [1764000003] EVENT SESSION_START
            """;

        var result = ModLogParser.Parse(log);

        Assert.False(result.PeerDepartureReported);
        Assert.Empty(result.Peers);
    }
}
