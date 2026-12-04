using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;

namespace SekiroCoopHub.Tests;

public sealed class StandaloneLaunchTests
{
    [Fact]
    public async Task SteamClosedAndMissingManifestStillLaunchesExecutableDirectly()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var game = CreateGame(exe, GameCompatibility.Unknown, "1.06", steamManifestFound: false);
        var starter = new RecordingProcessStarter();
        var service = CreateService(starter, ConfirmStartup(4242));

        var result = await service.LaunchAsync(game);

        Assert.Equal(LaunchStatus.GameProcessDetected, result.Status);
        Assert.True(result.Succeeded);
        var request = Assert.Single(starter.Requests);
        Assert.Equal(exe, request.FileName);
        Assert.Empty(request.Arguments);
        Assert.Equal(temp.Path, request.WorkingDirectory);
        Assert.Contains("still running after startup confirmation", result.Message);
        Assert.Contains("without the multiplayer mod", result.Message);
        Assert.Contains("multiplayer compatibility are unknown", result.Message);
    }

    [Fact]
    public async Task VerifiedUnsupportedBuildCanLaunchButWarnsThatMultiplayerIsUnavailable()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var game = CreateGame(exe, GameCompatibility.Unsupported, "1.5.0.0", steamManifestFound: false);
        var starter = new RecordingProcessStarter();
        var service = CreateService(starter, ConfirmStartup(4242));

        var result = await service.LaunchAsync(game);

        Assert.Equal(LaunchStatus.GameProcessDetected, result.Status);
        Assert.Single(starter.Requests);
        Assert.Contains("verified as unsupported", result.Message);
    }

    [Fact]
    public async Task MissingExecutablePathIsRefusedWithoutLaunchingAnything()
    {
        using var temp = new TempDir();
        var game = CreateGame(temp.File("missing.exe"), GameCompatibility.Unknown, "1.06");
        var starter = new RecordingProcessStarter();
        var service = CreateService(starter, new FakeGameProcessQuery());

        var validation = service.Validate(game);
        var result = await service.LaunchAsync(game);

        Assert.False(validation.CanLaunch);
        Assert.Equal(LaunchStatus.Refused, result.Status);
        Assert.Contains("Game executable not found", result.Message);
        Assert.Empty(starter.Requests);
    }

    [Fact]
    public async Task InvalidExecutableStatusIsRefusedWithoutLaunchingAnything()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        File.WriteAllText(exe, "not a pe file");
        var game = new GameInstallation
        {
            InstallationStatus = GameInstallationStatus.ExecutableInvalid,
            Compatibility = GameCompatibility.Unknown,
            ExecutablePath = exe,
            GameDirectory = temp.Path,
            ExecutableExists = true,
            ExecutableValid = false
        };
        var starter = new RecordingProcessStarter();
        var service = CreateService(starter, new FakeGameProcessQuery());

        var result = await service.LaunchAsync(game);

        Assert.Equal(LaunchStatus.Refused, result.Status);
        Assert.Contains("not a valid Windows executable", result.Message);
        Assert.Empty(starter.Requests);
    }

    [Fact]
    public async Task AlreadyRunningSekiroIsRefusedWithoutStartingAnotherInstance()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var game = CreateGame(exe, GameCompatibility.Unknown, "1.06");
        var starter = new RecordingProcessStarter();
        var query = new FakeGameProcessQuery();
        query.NamedProcesses["sekiro"] = new List<int> { 777 };
        var service = CreateService(starter, query);

        var validation = service.Validate(game);
        var result = await service.LaunchAsync(game);

        Assert.False(validation.CanLaunch);
        Assert.Contains("already running", validation.Message);
        Assert.Equal(LaunchStatus.Refused, result.Status);
        Assert.Empty(starter.Requests);
    }

    [Fact]
    public async Task ProcessStartFailureIsReportedAccurately()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var game = CreateGame(exe, GameCompatibility.Unknown, "1.06");
        var starter = new RecordingProcessStarter
        {
            Result = ProcessStartOutcome.Failure("Access is denied.")
        };
        var service = CreateService(starter, new FakeGameProcessQuery());

        var result = await service.LaunchAsync(game);

        Assert.Equal(LaunchStatus.Failed, result.Status);
        Assert.False(result.Succeeded);
        Assert.Contains("Access is denied", result.Message);
        Assert.Single(starter.Requests);
    }

    [Fact]
    public async Task ImmediateExitIsReportedAsFailureNotAsConfirmedStartup()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var game = CreateGame(exe, GameCompatibility.Unknown, "1.06");
        var starter = new RecordingProcessStarter();
        var service = CreateService(starter, new FakeGameProcessQuery());

        var result = await service.LaunchAsync(game);

        Assert.Equal(LaunchStatus.Failed, result.Status);
        Assert.False(result.Succeeded);
        Assert.Contains("exited immediately", result.Message);
        Assert.DoesNotContain("still running", result.Message);
        Assert.Single(starter.Requests);
    }

    [Fact]
    public async Task UnknownProcessIdIsNotReportedAsConfirmedStartup()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var game = CreateGame(exe, GameCompatibility.Unknown, "1.06");
        var starter = new RecordingProcessStarter { Result = ProcessStartOutcome.Success(null) };
        var service = CreateService(starter, new FakeGameProcessQuery());

        var result = await service.LaunchAsync(game);

        Assert.Equal(LaunchStatus.CommandAccepted, result.Status);
        Assert.Contains("could not confirm", result.Message);
        Assert.DoesNotContain("still running", result.Message);
    }

    private static StandaloneGameLaunchService CreateService(
        RecordingProcessStarter starter,
        FakeGameProcessQuery query)
    {
        var service = new StandaloneGameLaunchService(starter, query, new TestLogger())
        {
            StartupConfirmationDelay = TimeSpan.Zero
        };
        return service;
    }

    private static FakeGameProcessQuery ConfirmStartup(int processId)
    {
        var query = new FakeGameProcessQuery();
        query.RunningProcessIds.Add(processId);
        return query;
    }

    private static GameInstallation CreateGame(
        string executablePath,
        GameCompatibility compatibility,
        string version,
        bool steamManifestFound = false) => new()
    {
        InstallationStatus = GameInstallationStatus.ReadyToLaunch,
        Compatibility = compatibility,
        ExecutablePath = executablePath,
        GameDirectory = Path.GetDirectoryName(executablePath),
        ExecutableExists = File.Exists(executablePath),
        ExecutableValid = true,
        VersionKnown = true,
        DetectedVersion = version,
        BuildTrust = compatibility switch
        {
            GameCompatibility.Supported => GameBuildTrust.VerifiedSupported,
            GameCompatibility.Unsupported => GameBuildTrust.VerifiedUnsupported,
            _ => GameBuildTrust.Unknown
        },
        SteamManifestFound = steamManifestFound,
        SteamRunning = false
    };
}
