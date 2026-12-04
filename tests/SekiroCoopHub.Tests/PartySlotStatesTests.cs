using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Tests;

public sealed class PartySlotStatesTests
{
    [Fact]
    public void UnconfiguredIdleLocalSlotIsEmpty()
    {
        Assert.Equal(PartySlotState.Empty, PartySlotStates.ForLocal(false, false, false));
    }

    [Fact]
    public void ConfiguredLocalSlotIsConnectingUntilTheGameRuns()
    {
        Assert.Equal(PartySlotState.Connecting, PartySlotStates.ForLocal(true, false, false));
    }

    [Fact]
    public void RunningGameWithoutPeerEvidenceIsUnknownNotConnected()
    {
        Assert.Equal(PartySlotState.Unknown, PartySlotStates.ForLocal(true, true, false));
        Assert.Equal(PartySlotState.Unknown, PartySlotStates.ForLocal(false, true, false));
    }

    [Fact]
    public void PeerEvidenceMarksLocalSlotConnected()
    {
        Assert.Equal(PartySlotState.Connected, PartySlotStates.ForLocal(false, false, true));
        Assert.Equal(PartySlotState.Connected, PartySlotStates.ForLocal(true, true, true));
    }

    [Fact]
    public void CompanionNeedsPeerEvidenceToBeConnected()
    {
        Assert.Equal(PartySlotState.Connected, PartySlotStates.ForCompanion(true, false));
        Assert.Equal(PartySlotState.Connected, PartySlotStates.ForCompanion(true, true));
    }

    [Fact]
    public void CompanionWithoutEvidenceIsDisconnectedOnlyAfterDeparture()
    {
        Assert.Equal(PartySlotState.Disconnected, PartySlotStates.ForCompanion(false, true));
        Assert.Equal(PartySlotState.Empty, PartySlotStates.ForCompanion(false, false));
    }

    [Theory]
    [InlineData(PartySlotState.Empty, "EMPTY")]
    [InlineData(PartySlotState.Connecting, "CONNECTING")]
    [InlineData(PartySlotState.Connected, "CONNECTED")]
    [InlineData(PartySlotState.Disconnected, "DISCONNECTED")]
    [InlineData(PartySlotState.Unknown, "UNKNOWN")]
    public void LabelsAreStableEnglishText(PartySlotState state, string expected)
    {
        Assert.Equal(expected, PartySlotStates.Label(state));
    }
}
