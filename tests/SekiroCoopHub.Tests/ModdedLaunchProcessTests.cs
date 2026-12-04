using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;
using SekiroCoopHub.ModIntegration;

namespace SekiroCoopHub.Tests;

public sealed class ModdedLaunchProcessTests
{
    [Fact]
    public async Task NewGameProcessIsReportedWithoutClaimingTheModLoaded()
    {
        using var fixture = new ModProcessFixture();
        fixture.Service.GameStartTimeout = TimeSpan.FromSeconds(2);
        fixture.Service.PollInterval = TimeSpan.FromMilliseconds(5);
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());
        fixture.Query.FindProcessIdsSequence.Enqueue(new[] { 200 });

        var result = await fixture.Service.LaunchAsync(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.Equal(LaunchStatus.GameProcessDetected, result.Status);
        Assert.Equal(200, result.ProcessId);
        Assert.Contains("not that Sekiro Co-op loaded", result.Message);
        Assert.DoesNotContain("mod loaded successfully", result.Message, StringComparison.OrdinalIgnoreCase);
        var request = Assert.Single(fixture.Runner.Requests);
        Assert.Equal(new[] { "launch", "-p", fixture.ProfilePath }, request.Arguments);
        Assert.Equal(fixture.Mod.RootPath, request.WorkingDirectory);
        Assert.True(fixture.Runner.Process.Disposed);
    }

    [Fact]
    public async Task PreExistingSekiroProcessIsNeverCountedAsTheModdedLaunch()
    {
        using var fixture = new ModProcessFixture();
        fixture.Service.GameStartTimeout = TimeSpan.FromMilliseconds(80);
        fixture.Service.PollInterval = TimeSpan.FromMilliseconds(10);
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());
        fixture.Query.FindProcessIdsSequence.Enqueue(new[] { 100 });
        fixture.Query.NamedProcesses["sekiro"] = new List<int> { 100 };

        var result = await fixture.Service.LaunchAsync(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.Equal(LaunchStatus.CommandAccepted, result.Status);
        Assert.NotEqual(100, result.ProcessId);
        Assert.Equal(fixture.Runner.Process.Id, result.ProcessId);
        Assert.Contains("no new Sekiro process", result.Message);
    }

    [Fact]
    public async Task Me3NonZeroExitIsReportedAsFailureWithCapturedOutput()
    {
        using var fixture = new ModProcessFixture();
        fixture.Service.GameStartTimeout = TimeSpan.Zero;
        fixture.Runner.Process.HasExited = true;
        fixture.Runner.Process.ExitCode = 3;
        fixture.Runner.Process.StandardError = "profile could not be loaded";
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());

        var result = await fixture.Service.LaunchAsync(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.Equal(LaunchStatus.Failed, result.Status);
        Assert.False(result.Succeeded);
        Assert.Contains("exited with code 3", result.Message);
        Assert.Contains("profile could not be loaded", result.StandardError);
    }

    [Fact]
    public async Task Me3ZeroExitWithoutANewGameProcessIsNotReportedAsSuccess()
    {
        using var fixture = new ModProcessFixture();
        fixture.Service.GameStartTimeout = TimeSpan.Zero;
        fixture.Runner.Process.HasExited = true;
        fixture.Runner.Process.ExitCode = 0;
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());

        var result = await fixture.Service.LaunchAsync(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.Equal(LaunchStatus.CommandAccepted, result.Status);
        Assert.Null(result.ProcessId);
        Assert.Contains("do not assume the mod loaded", result.Message);
    }

    [Fact]
    public async Task GameProcessThatAppearsAfterMe3ExitsWithZeroIsStillDetected()
    {
        using var fixture = new ModProcessFixture();
        fixture.Service.GameStartTimeout = TimeSpan.FromSeconds(2);
        fixture.Service.PollInterval = TimeSpan.FromMilliseconds(10);
        fixture.Runner.Process.HasExited = true;
        fixture.Runner.Process.ExitCode = 0;
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());
        fixture.Query.FindProcessIdsSequence.Enqueue(Array.Empty<int>());
        fixture.Query.FindProcessIdsSequence.Enqueue(new[] { 300 });

        var result = await fixture.Service.LaunchAsync(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.Equal(LaunchStatus.GameProcessDetected, result.Status);
        Assert.Equal(300, result.ProcessId);
    }

    [Fact]
    public async Task CancellationIsReportedAndTheMe3HandleIsDisposed()
    {
        using var fixture = new ModProcessFixture();
        fixture.Service.GameStartTimeout = TimeSpan.FromSeconds(10);
        fixture.Service.PollInterval = TimeSpan.FromMilliseconds(10);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var result = await fixture.Service.LaunchAsync(
            fixture.Mod,
            fixture.Game,
            new LauncherSettings(),
            cts.Token);

        Assert.Equal(LaunchStatus.CommandAccepted, result.Status);
        Assert.Contains("cancelled", result.Message);
        Assert.True(fixture.Runner.Process.Disposed);
    }

    [Fact]
    public async Task Me3StartFailureIsReportedWithoutAPhantomSuccess()
    {
        using var fixture = new ModProcessFixture();
        fixture.Runner.StartException = new IOException("me3 executable could not be started");

        var result = await fixture.Service.LaunchAsync(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.Equal(LaunchStatus.Failed, result.Status);
        Assert.Contains("Could not start me3", result.Message);
        Assert.Contains("could not be started", result.Message);
    }

    private sealed class ModProcessFixture : IDisposable
    {
        private readonly TempDir _temp = new();

        public ModProcessFixture()
        {
            var exe = _temp.File("sekiro.exe");
            TestFiles.WriteMinimalExecutable(exe);
            var dll = _temp.File(AppConstants.ModDllName);
            TestFiles.WriteMinimalDll(dll);
            var settings = _temp.File(AppConstants.ModSettingsFileName);
            File.WriteAllText(settings, "[SekiroTogether]\npassword = test\n");
            ProfilePath = Path.Combine(_temp.Path, AppConstants.ModProfileFileName);

            Mod = new ModInstallation
            {
                Compatibility = ModCompatibility.Compatible,
                RootPath = _temp.Path,
                DllPath = dll,
                SettingsPath = settings,
                DllDetected = true,
                DllStructurallyValid = true,
                VersionIdentified = true,
                VersionVerified = true,
                GameCompatibilityVerified = true,
                Version = "1.0.11-beta"
            };

            Game = new GameInstallation
            {
                InstallationStatus = GameInstallationStatus.ReadyToLaunch,
                Compatibility = GameCompatibility.Supported,
                ExecutablePath = exe,
                GameDirectory = _temp.Path,
                ExecutableExists = true,
                ExecutableValid = true,
                VersionKnown = true,
                DetectedVersion = "1.06",
                BuildTrust = GameBuildTrust.VerifiedSupported,
                GameBuildLabel = "Steam 1.06 (test)",
                SteamManifestFound = true,
                SteamRunning = true
            };

            Service = new GameLaunchService(
                new StubModInstallationService { ProfilePath = ProfilePath },
                new FixedMe3Locator("me3.exe"),
                new ModCompatibilityService(),
                new CrackedBuildCompatibilityService(new TestLogger()),
                Runner,
                new RecordingProcessStarter(),
                Query,
                new TestLogger());
            Service.OutputReadTimeout = TimeSpan.Zero;
        }

        public FakeProcessRunner Runner { get; } = new();
        public FakeGameProcessQuery Query { get; } = new();
        public GameLaunchService Service { get; }
        public ModInstallation Mod { get; }
        public GameInstallation Game { get; }
        public string ProfilePath { get; }

        public void Dispose() => _temp.Dispose();
    }
}
