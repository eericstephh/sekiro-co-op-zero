using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;

namespace SekiroCoopHub.Tests;

public sealed class GameExecutableDetectionTests
{
    private static readonly GameVersionEvidence Known106 = new(
        "1.06",
        "1.06",
        "1.06",
        true,
        "Test version resource",
        "Test-only version evidence.");

    [Fact]
    public async Task ExecutableIsDetectedWithoutSteamManifest()
    {
        using var temp = new TempDir();
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        var service = new GameDetectionService(
            new TestLogger(),
            new FixedVersionDetector(Known106),
            new FixedBuildVerifier(GameBuildEvidence.Unknown));

        var result = await service.DetectInDirectoryAsync(temp.Path);

        Assert.Equal(GameInstallationStatus.ReadyToLaunch, result.InstallationStatus);
        Assert.Equal("Detected", result.InstallationStatusTitle);
        Assert.Equal("Valid", result.ExecutableStatusDisplay);
        Assert.Equal("Available", result.StandaloneLaunchDisplay);
        Assert.True(result.ExecutableExists);
        Assert.True(result.ExecutableValid);
        Assert.False(result.SteamManifestFound);
        Assert.Equal(GameCompatibility.Unknown, result.Compatibility);
        Assert.Equal("Unknown", result.GameBuildDisplay);
        Assert.Contains(result.Issues, issue => issue.Code == "manifest-missing");
        Assert.Contains(result.Issues, issue => issue.Code == "build-unknown");

        var starter = new RecordingProcessStarter();
        var standalone = new StandaloneGameLaunchService(starter, new FakeGameProcessQuery(), new TestLogger());
        Assert.True(standalone.Validate(result).CanLaunch);
    }

    [Fact]
    public async Task MissingExecutableIsReportedAsExecutableMissing()
    {
        using var temp = new TempDir();
        var service = new GameDetectionService(
            new TestLogger(),
            new FixedVersionDetector(Known106),
            new FixedBuildVerifier(GameBuildEvidence.Unknown));

        var result = await service.DetectInDirectoryAsync(temp.Path);

        Assert.Equal(GameInstallationStatus.ExecutableMissing, result.InstallationStatus);
        Assert.False(result.ExecutableExists);
        Assert.Equal(Path.Combine(temp.Path, "sekiro.exe"), result.ExecutablePath);
        Assert.Equal(GameCompatibility.NotFound, result.Compatibility);
        Assert.Equal("Not found", result.ExecutableStatusDisplay);
        Assert.Equal("Unavailable", result.StandaloneLaunchDisplay);
    }

    [Fact]
    public async Task MissingFolderIsReportedAsNotDetected()
    {
        using var temp = new TempDir();
        var service = new GameDetectionService(
            new TestLogger(),
            new FixedVersionDetector(Known106),
            new FixedBuildVerifier(GameBuildEvidence.Unknown));

        var result = await service.DetectInDirectoryAsync(temp.File("does-not-exist"));

        Assert.Equal(GameInstallationStatus.NotDetected, result.InstallationStatus);
        Assert.False(result.ExecutableExists);
        Assert.Contains(result.Issues, issue => issue.Code == "directory-missing");
    }

    [Fact]
    public async Task InvalidExecutableIsNeverLaunchable()
    {
        using var temp = new TempDir();
        await File.WriteAllTextAsync(temp.File("sekiro.exe"), "this is not a windows executable");
        var service = new GameDetectionService(
            new TestLogger(),
            new FixedVersionDetector(Known106),
            new FixedBuildVerifier(GameBuildEvidence.VerifiedSupported("Steam 1.06", "Test", "Test-only verifier.")));

        var result = await service.DetectInDirectoryAsync(temp.Path);

        Assert.Equal(GameInstallationStatus.ExecutableInvalid, result.InstallationStatus);
        Assert.False(result.ExecutableValid);
        Assert.Equal(GameCompatibility.Unknown, result.Compatibility);
        Assert.Equal(GameBuildTrust.Unknown, result.BuildTrust);
        Assert.Contains(result.Issues, issue => issue.Code == "executable-invalid");

        var starter = new RecordingProcessStarter();
        var standalone = new StandaloneGameLaunchService(starter, new FakeGameProcessQuery(), new TestLogger());
        var validation = standalone.Validate(result);

        Assert.False(validation.CanLaunch);
        Assert.Contains("not a valid Windows executable", validation.Message);
        Assert.Empty(starter.Requests);
    }

    [Fact]
    public async Task UnknownMetadataKeepsInstallationLaunchableButBuildUnknown()
    {
        using var temp = new TempDir();
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        var service = new GameDetectionService(
            new TestLogger(),
            new FixedVersionDetector(GameVersionEvidence.None),
            new FixedBuildVerifier(GameBuildEvidence.Unknown));

        var result = await service.DetectInDirectoryAsync(temp.Path);

        Assert.Equal(GameInstallationStatus.ReadyToLaunch, result.InstallationStatus);
        Assert.False(result.VersionKnown);
        Assert.Equal("Not available", result.ExecutableMetadataDisplay);
        Assert.Equal(GameCompatibility.Unknown, result.Compatibility);
        Assert.Contains(result.Issues, issue => issue.Code == "metadata-unreadable");

        var starter = new RecordingProcessStarter();
        var standalone = new StandaloneGameLaunchService(starter, new FakeGameProcessQuery(), new TestLogger());
        Assert.True(standalone.Validate(result).CanLaunch);
    }

    [Fact]
    public async Task ParentFolderWithLooseExecutableResolvesToCompleteInstall()
    {
        using var temp = new TempDir();
        // A selected parent folder holds an unpacked patch: sekiro.exe plus a bare header,
        // but no Data*.bdt. The real install lives one level down.
        TestFiles.WriteMinimalExecutable(temp.File("sekiro.exe"));
        await File.WriteAllBytesAsync(temp.File("Data1.bhd"), new byte[32]);

        var install = Path.Combine(temp.Path, "Sekiro Shadows Die Twice");
        Directory.CreateDirectory(install);
        TestFiles.WriteMinimalExecutable(Path.Combine(install, "sekiro.exe"));
        await File.WriteAllBytesAsync(Path.Combine(install, "Data1.bdt"), new byte[64]);

        var service = new GameDetectionService(
            new TestLogger(),
            new FixedVersionDetector(Known106),
            new FixedBuildVerifier(GameBuildEvidence.Unknown));

        var result = await service.DetectInDirectoryAsync(temp.Path);

        Assert.Equal(GameInstallationStatus.ReadyToLaunch, result.InstallationStatus);
        Assert.Equal(install, result.GameDirectory);
        Assert.Equal(Path.Combine(install, "sekiro.exe"), result.ExecutablePath);
    }

    [Fact]
    public void GameDataArchivesRequireABulkBdtArchive()
    {
        using var temp = new TempDir();
        File.WriteAllBytes(temp.File("Data1.bhd"), new byte[32]);
        Assert.False(GameExecutableValidator.HasGameDataArchives(temp.Path));

        File.WriteAllBytes(temp.File("Data1.bdt"), new byte[64]);
        Assert.True(GameExecutableValidator.HasGameDataArchives(temp.Path));
    }

    [Fact]
    public void VersionDetectorTreatsNonExecutableBytesAsUnknown()
    {
        using var temp = new TempDir();
        var path = temp.File("sekiro.exe");
        File.WriteAllText(path, "not an executable");

        var evidence = new GameVersionDetector().Inspect(path);

        Assert.False(evidence.IsKnown);
        Assert.Equal(GameVersionEvidence.None.Method, evidence.Method);
    }
}
