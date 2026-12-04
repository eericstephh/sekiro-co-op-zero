namespace SekiroCoopHub.Core.Models;

public enum PartySlotState
{
    Empty,
    Connecting,
    Connected,
    Disconnected,
    Unknown
}

/// <summary>
/// Derives display states from launcher configuration and mod-log evidence only.
/// A state never implies a player the mod did not report.
/// </summary>
public static class PartySlotStates
{
    public static string Label(PartySlotState state) => state switch
    {
        PartySlotState.Connecting => "CONNECTING",
        PartySlotState.Connected => "CONNECTED",
        PartySlotState.Disconnected => "DISCONNECTED",
        PartySlotState.Unknown => "UNKNOWN",
        _ => "EMPTY"
    };

    public static PartySlotState ForLocal(bool configured, bool gameRunning, bool peerEvidence)
    {
        if (peerEvidence)
        {
            return PartySlotState.Connected;
        }

        if (gameRunning)
        {
            return PartySlotState.Unknown;
        }

        return configured ? PartySlotState.Connecting : PartySlotState.Empty;
    }

    public static PartySlotState ForCompanion(bool peerEvidence, bool peerDeparted)
    {
        if (peerEvidence)
        {
            return PartySlotState.Connected;
        }

        return peerDeparted ? PartySlotState.Disconnected : PartySlotState.Empty;
    }
}
