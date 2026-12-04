using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class StandaloneGameLaunchService : IStandaloneGameLaunchService
{
    private readonly IProcessStarter _processStarter;
    private readonly IGameProcessQuery _processQuery;
    private readonly IAppLogger _logger;

    public StandaloneGameLaunchService(
        IProcessStarter processStarter,
        IGameProcessQuery processQuery,
        IAppLogger logger)
    {
        _processStarter = processStarter;
        _processQuery = processQuery;
        _logger = logger;
    }

    public TimeSpan StartupConfirmationDelay { get; set; } = TimeSpan.FromSeconds(3);

    public LaunchValidation Validate(GameInstallation game)
    {
        if (game.InstallationStatus != GameInstallationStatus.ReadyToLaunch)
        {
            return LaunchValidation.Refuse(game.InstallationStatus switch
            {
                GameInstallationStatus.ExecutableInvalid =>
                    "Game executable detected, but it is not a valid Windows executable.",
                GameInstallationStatus.ExecutableMissing or
                    GameInstallationStatus.InstallationDetected or
                    GameInstallationStatus.NotDetected =>
                    "Game executable not found. Choose the game folder that contains sekiro.exe.",
                _ => "Game executable not found. Choose the game folder that contains sekiro.exe."
            });
        }

        var check = GameExecutableValidator.Validate(game.ExecutablePath);
        if (!check.IsValid)
        {
            return LaunchValidation.Refuse(check.Message);
        }

        if (_processQuery.FindProcessIds("sekiro").Count > 0)
        {
            return LaunchValidation.Refuse(
                "Sekiro is already running. Close it before the launcher starts another instance.");
        }

        return LaunchValidation.Ready(CompatibilityNotice(game));
    }

    public async Task<LaunchResult> LaunchAsync(
        GameInstallation game,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var validation = Validate(game);
        if (!validation.CanLaunch)
        {
            _logger.Warn("StandaloneLaunch", validation.Message);
            return new LaunchResult
            {
                Status = LaunchStatus.Refused,
                Message = validation.Message
            };
        }

        var executable = game.ExecutablePath!;
        var workingDirectory = game.GameDirectory is { } directory && Directory.Exists(directory)
            ? directory
            : Path.GetDirectoryName(executable);

        var outcome = _processStarter.Start(new ProcessStartRequest(
            executable,
            Array.Empty<string>(),
            workingDirectory));

        if (!outcome.Started)
        {
            var error = outcome.ErrorMessage ?? "Windows did not report the process as started.";
            _logger.Error("StandaloneLaunch", $"Direct launch failed: {error}");
            return new LaunchResult
            {
                Status = LaunchStatus.Failed,
                Message = $"Sekiro could not be started: {error}"
            };
        }

        if (outcome.ProcessId is not { } processId)
        {
            _logger.Warn(
                "StandaloneLaunch",
                "Windows accepted the direct launch, but no process id was returned; liveness could not be confirmed.");
            return new LaunchResult
            {
                Status = LaunchStatus.CommandAccepted,
                Message =
                    "Windows accepted the direct launch, but the launcher could not confirm that sekiro.exe is running. " +
                    CompatibilityNotice(game)
            };
        }

        if (StartupConfirmationDelay > TimeSpan.Zero)
        {
            await Task.Delay(StartupConfirmationDelay, cancellationToken).ConfigureAwait(false);
        }

        if (!_processQuery.IsProcessRunning(processId))
        {
            _logger.Warn(
                "StandaloneLaunch",
                $"sekiro.exe (PID {processId}) exited immediately after the direct launch.");
            return new LaunchResult
            {
                Status = LaunchStatus.Failed,
                ProcessId = processId,
                Message =
                    $"sekiro.exe started but exited immediately (PID {processId}). The launcher did not confirm a running game. " +
                    "Check the game files and Steam; no mod files were changed."
            };
        }

        _logger.Info(
            "StandaloneLaunch",
            $"Confirmed sekiro.exe running directly without the multiplayer mod. PID: {processId}.");

        return new LaunchResult
        {
            Status = LaunchStatus.GameProcessDetected,
            ProcessId = processId,
            Message =
                $"sekiro.exe started directly without the multiplayer mod (PID {processId}) and was still running after startup confirmation. " +
                CompatibilityNotice(game) +
                " The launcher did not modify game files or multiplayer configuration."
        };
    }

    private static string CompatibilityNotice(GameInstallation game) => game.Compatibility switch
    {
        GameCompatibility.Supported =>
            "The game build was verified as compatible with Sekiro Co-op, but the multiplayer mod was not loaded.",
        GameCompatibility.Unsupported =>
            "The game build was verified as unsupported by Sekiro Co-op; multiplayer is unavailable.",
        _ when game.IsCrackedInstall =>
            "Cracked installation detected. The actual game build is unknown, so only standalone launch is available. " +
            "The multiplayer mod was not loaded.",
        _ =>
            "The actual game build and multiplayer compatibility are unknown; the multiplayer mod was not loaded."
    };
}
