namespace SekiroCoopHub.Core.Models;

public sealed record LaunchValidation(bool CanLaunch, string Message)
{
    public static LaunchValidation Ready(string message = "") => new(true, message);

    public static LaunchValidation Refuse(string message) => new(false, message);
}

public sealed record ProcessStartRequest(
    string FileName,
    IReadOnlyList<string> Arguments,
    string? WorkingDirectory);

public sealed record ProcessStartOutcome(bool Started, int? ProcessId, string? ErrorMessage)
{
    public static ProcessStartOutcome Success(int? processId) => new(true, processId, null);

    public static ProcessStartOutcome Failure(string message) => new(false, null, message);
}
