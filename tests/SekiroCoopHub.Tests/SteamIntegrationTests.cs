using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;

namespace SekiroCoopHub.Tests;

public sealed class SteamIntegrationTests
{
    [Fact]
    public async Task SteamClosedIsInformationalAndIndependent()
    {
        using var temp = new TempDir();
        var game = new GameInstallation
        {
            InstallationStatus = GameInstallationStatus.ReadyToLaunch,
            Compatibility = GameCompatibility.Supported,
            SteamManifestFound = true,
            SteamManifestPath = temp.File("appmanifest_814380.acf"),
            SteamBuildId = "123456",
            SteamRunning = false
        };
        var service = new SteamIntegrationService(() => temp.Path, () => false);

        var result = await service.InspectAsync(game);

        Assert.True(result.SteamInstalled);
        Assert.False(result.SteamRunning);
        Assert.True(result.ManifestFound);
        Assert.Equal("Steam is not running", result.ProcessLabel);
        Assert.Equal("123456", result.BuildLabel);
        Assert.Contains("informational", result.Summary);
    }

    [Fact]
    public async Task MissingManifestDoesNotBecomeAnUnsupportedInstallation()
    {
        using var temp = new TempDir();
        var game = new GameInstallation
        {
            InstallationStatus = GameInstallationStatus.ReadyToLaunch,
            Compatibility = GameCompatibility.Unknown,
            SteamManifestFound = false,
            SteamRunning = true
        };
        var service = new SteamIntegrationService(() => temp.Path, () => true);

        var result = await service.InspectAsync(game);

        Assert.False(result.ManifestFound);
        Assert.Equal("Sekiro manifest not found", result.ManifestLabel);
        Assert.Contains("Standalone executable launch may still be available", result.Summary);
        Assert.Contains("Sekiro Co-op itself needs Steam", result.IndependenceNote);
    }

    [Fact]
    public async Task MissingSteamInstallationIsReportedSeparatelyFromTheGame()
    {
        var game = new GameInstallation
        {
            InstallationStatus = GameInstallationStatus.ReadyToLaunch,
            Compatibility = GameCompatibility.Unknown,
            SteamManifestFound = false,
            SteamRunning = false
        };
        var service = new SteamIntegrationService(() => null, () => false);

        var result = await service.InspectAsync(game);

        Assert.False(result.SteamInstalled);
        Assert.Equal("Steam installation not detected", result.InstallationLabel);
        Assert.Equal("Steam is not running", result.ProcessLabel);
    }
}
