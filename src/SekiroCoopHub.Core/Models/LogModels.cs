namespace SekiroCoopHub.Core.Models;

public enum AppLogLevel
{
    Trace,
    Debug,
    Information,
    Warning,
    Error,
    Critical
}

public sealed record LogEntry(
    DateTimeOffset Timestamp,
    AppLogLevel Level,
    string Category,
    string Message,
    string? Exception = null)
{
    public string LevelLabel => Level switch
    {
        AppLogLevel.Trace => "TRACE",
        AppLogLevel.Debug => "DEBUG",
        AppLogLevel.Information => "INFO",
        AppLogLevel.Warning => "WARN",
        AppLogLevel.Error => "ERROR",
        AppLogLevel.Critical => "CRIT",
        _ => Level.ToString().ToUpperInvariant()
    };

    public string FormatLine() =>
        $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{LevelLabel}] [{Category}] {Message}" +
        (string.IsNullOrWhiteSpace(Exception) ? string.Empty : Environment.NewLine + Exception);
}
