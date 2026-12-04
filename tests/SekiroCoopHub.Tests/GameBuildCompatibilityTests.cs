using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;

namespace SekiroCoopHub.Tests;

public sealed class GameBuildCompatibilityTests
{
    private static readonly GameVersionEvidence Metadata150 = new(
        "1.5.0.0",
        "1.5.0.0",
        "1.5.0.0",
        true,
        "Test executable metadata",
        "Test-only FileVersionInfo metadata. Not proof of the game build.");

    [Fact]
    public async Task FileVersionMetadata150IsNotAutomaticallyUnsupported()
    {
        using var temp = new TempDir();
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        var service = CreateService(Metadata150, GameBuildEvidence.Unknown);

        var result = await service.DetectInDirectoryAsync(temp.Path);

        Assert.Equal(GameCompatibility.Unknown, result.Compatibility);
        Assert.Equal("1.5.0.0", result.ExecutableMetadataDisplay);
        Assert.Equal("Unknown", result.GameBuildDisplay);
        Assert.DoesNotContain(result.Issues, issue => issue.Code is "build-unsupported" or "version-mismatch");
        Assert.Contains(result.Issues, issue => issue.Code == "build-unknown");
    }

    [Fact]
    public async Task MissingSteamManifestDoesNotAutomaticallyMeanUnsupported()
    {
        using var temp = new TempDir();
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        var service = CreateService(Metadata150, GameBuildEvidence.Unknown);

        var result = await service.DetectInDirectoryAsync(temp.Path);

        Assert.False(result.SteamManifestFound);
        Assert.NotEqual(GameCompatibility.Unsupported, result.Compatibility);
        Assert.Contains(result.Issues, issue => issue.Code == "manifest-missing");
    }

    [Fact]
    public async Task UnknownActualBuildProducesUnknownCompatibility()
    {
        using var temp = new TempDir();
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        var service = CreateService(Metadata150, GameBuildEvidence.Unknown);
        var game = await service.DetectInDirectoryAsync(temp.Path);

        var compatibility = new ModCompatibilityService().Evaluate(game, CreateMod(temp));

        Assert.Equal(MultiplayerCompatibilityState.CompatibilityUnknown, compatibility.State);
        Assert.False(compatibility.CanLaunch);
        Assert.Contains("actual game build could not be verified", compatibility.Detail);
        Assert.Contains("1.5.0.0", compatibility.Detail);
        Assert.DoesNotContain("not supported", compatibility.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task VerifiedSupportedBuildProducesCompatible()
    {
        using var temp = new TempDir();
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        var verified = GameBuildEvidence.VerifiedSupported(
            "Steam 1.06",
            "Test trusted fingerprint",
            "Test-only verified supported build.");
        var service = CreateService(Metadata150, verified);

        var game = await service.DetectInDirectoryAsync(temp.Path);
        var compatibility = new ModCompatibilityService().Evaluate(game, CreateMod(temp));

        Assert.Equal(GameCompatibility.Supported, game.Compatibility);
        Assert.Equal("Steam 1.06", game.GameBuildDisplay);
        Assert.Equal(MultiplayerCompatibilityState.Compatible, compatibility.State);
        Assert.True(compatibility.CanLaunch);
    }

    [Fact]
    public async Task VerifiedUnsupportedBuildProducesUnsupported()
    {
        using var temp = new TempDir();
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        var verified = GameBuildEvidence.VerifiedUnsupported(
            "Steam build 1.5",
            "Test trusted fingerprint",
            "Test-only verified unsupported build.");
        var service = CreateService(Metadata150, verified);

        var game = await service.DetectInDirectoryAsync(temp.Path);
        var compatibility = new ModCompatibilityService().Evaluate(game, CreateMod(temp));
        var starter = new RecordingProcessStarter();

        var standalone = new StandaloneGameLaunchService(starter, new FakeGameProcessQuery(), new TestLogger());

        Assert.Equal(GameCompatibility.Unsupported, game.Compatibility);
        Assert.Equal(MultiplayerCompatibilityState.UnsupportedGameVersion, compatibility.State);
        Assert.False(compatibility.CanLaunch);
        Assert.Contains("verified as unsupported", compatibility.Detail);
        Assert.True(standalone.Validate(game).CanLaunch);
    }

    [Fact]
    public void StandaloneLaunchEligibilityIsIndependentOfMultiplayerCompatibility()
    {
        using var temp = new TempDir();
        var exe = temp.File("sekiro.exe");
        TestFiles.WriteMinimalExecutable(exe);
        var starter = new RecordingProcessStarter();
        var standalone = new StandaloneGameLaunchService(starter, new FakeGameProcessQuery(), new TestLogger());

        foreach (var compatibility in new[]
                 {
                     GameCompatibility.Supported,
                     GameCompatibility.Unsupported,
                     GameCompatibility.Unknown
                 })
        {
            var game = new GameInstallation
            {
                InstallationStatus = GameInstallationStatus.ReadyToLaunch,
                Compatibility = compatibility,
                ExecutablePath = exe,
                GameDirectory = temp.Path,
                ExecutableExists = true,
                ExecutableValid = true
            };

            Assert.True(standalone.Validate(game).CanLaunch);
        }
    }

    private static GameDetectionService CreateService(
        GameVersionEvidence metadata,
        GameBuildEvidence build) =>
        new(
            new TestLogger(),
            new FixedVersionDetector(metadata),
            new FixedBuildVerifier(build));

    private static ModInstallation CreateMod(TempDir temp)
    {
        var dll = temp.File("sekiro_coop.dll");
        File.WriteAllText(dll, "test-dll");
        return new ModInstallation
        {
            Compatibility = ModCompatibility.Compatible,
            RootPath = temp.Path,
            DllPath = dll,
            Version = "1.0.11-beta"
        };
    }
}
