namespace SekiroCoopHub.Core.Models;

public sealed record PartyPeer(
    string Name,
    string Evidence,
    DateTimeOffset? SeenUtc,
    string Source,
    int? PingMs = null);

public sealed class SessionSnapshot
{
    public bool GameProcessRunning { get; init; }
    public int? GameProcessId { get; init; }
    public bool Me3ProcessRunning { get; init; }
    public bool ModLogExists { get; init; }
    public DateTimeOffset? ModLogLastWriteUtc { get; init; }
    public string? ModLogPath { get; init; }
    public string? LastLogLine { get; init; }
    public DateTimeOffset? LastLogLineUtc { get; init; }
    public IReadOnlyList<PartyPeer> Peers { get; init; } = Array.Empty<PartyPeer>();
    public PartyPeer? LatestConnection { get; init; }
    public string LocalRole { get; init; } = "Unknown";
    public JoinCodeInfo JoinCode { get; init; } = new();
    public bool PeerDepartureReported { get; init; }
    public bool HasVerifiedConnection => LatestConnection is not null || Peers.Count > 0;

    public string VerificationNote =>
        "Party information is parsed from Sekiro Co-op's own log. The in-game overlay is authoritative; " +
        "the launcher cannot query the mod directly and never assumes a connection.";
}

public enum LaunchStatus
{
    Refused,
    CommandAccepted,
    GameProcessDetected,
    Failed
}

public sealed class LaunchResult
{
    public LaunchStatus Status { get; init; }
    public int? ProcessId { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? StandardOutput { get; init; }
    public string? StandardError { get; init; }
    public DateTimeOffset CompletedUtc { get; init; } = DateTimeOffset.UtcNow;

    public bool Succeeded => Status is LaunchStatus.CommandAccepted or LaunchStatus.GameProcessDetected;
}

public sealed class BackupEntry
{
    public string FilePath { get; init; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; init; }
    public long SizeBytes { get; init; }
    public string DisplayName { get; init; } = string.Empty;
}

public sealed class BackupRestoreResult
{
    public LauncherSettings Settings { get; init; } = new();
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
    public bool ModSettingsRestored { get; init; }
}

public sealed record ModWriteResult(bool Success, IReadOnlyList<string> WrittenKeys, string? Error)
{
    public static ModWriteResult Ok(IReadOnlyList<string> keys) => new(true, keys, null);
    public static ModWriteResult Fail(string error) => new(false, Array.Empty<string>(), error);
}
