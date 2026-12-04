using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;

namespace SekiroCoopHub.Tests;

public sealed class ModCompatibilityTests
{
    [Fact]
    public void CompatibleGameStaysCompatibleWhenSteamIsClosed()
    {
        using var temp = new TempDir();
        var game = CreateGame(GameCompatibility.Supported, steamRunning: false);
        var mod = CreateMod(temp);

        var result = new ModCompatibilityService().Evaluate(game, mod);

        Assert.Equal(MultiplayerCompatibilityState.Compatible, result.State);
        Assert.True(result.CanLaunch);
        Assert.Equal("Compatible", result.Title);
        Assert.Contains("Steam running state is not part", result.Detail);
    }

    [Fact]
    public void UnsupportedGameVersionIsRejected()
    {
        using var temp = new TempDir();
        var game = CreateGame(GameCompatibility.Unsupported, version: "1.5.0.0", steamRunning: true);
        var mod = CreateMod(temp);

        var result = new ModCompatibilityService().Evaluate(game, mod);

        Assert.Equal(MultiplayerCompatibilityState.UnsupportedGameVersion, result.State);
        Assert.False(result.CanLaunch);
        Assert.Contains("verified as unsupported", result.Detail);
    }

    [Fact]
    public void MissingModIsReportedAsNotInstalled()
    {
        var game = CreateGame(GameCompatibility.Supported, steamRunning: true);
        var mod = new ModInstallation
        {
            Compatibility = ModCompatibility.NotFound,
            RootPath = null
        };

        var result = new ModCompatibilityService().Evaluate(game, mod);

        Assert.Equal(MultiplayerCompatibilityState.ModNotInstalled, result.State);
        Assert.Equal("Mod not installed", result.Title);
    }

    [Fact]
    public void IncompleteModIsReportedAsMissingFiles()
    {
        using var temp = new TempDir();
        var game = CreateGame(GameCompatibility.Supported, steamRunning: true);
        var mod = new ModInstallation
        {
            Compatibility = ModCompatibility.Incomplete,
            RootPath = temp.Path,
            DllPath = temp.File("sekiro_coop.dll")
        };

        var result = new ModCompatibilityService().Evaluate(game, mod);

        Assert.Equal(MultiplayerCompatibilityState.ModFilesIncomplete, result.State);
        Assert.Equal("Mod files incomplete", result.Title);
    }

    [Fact]
    public void UnverifiedModReleaseIsNotReportedAsCompatible()
    {
        using var temp = new TempDir();
        var game = CreateGame(GameCompatibility.Supported, steamRunning: true);
        var mod = CreateMod(temp);

        var unverified = new ModInstallation
        {
            Compatibility = ModCompatibility.Unverified,
            RootPath = temp.Path,
            DllPath = mod.DllPath,
            ReleaseVerificationDetail = "sekiro_coop.dll does not match any trusted release entry.",
            Version = "unknown"
        };

        var result = new ModCompatibilityService().Evaluate(game, unverified);

        Assert.Equal(MultiplayerCompatibilityState.ModReleaseUnverified, result.State);
        Assert.False(result.CanLaunch);
        Assert.Contains("does not match any trusted release entry", result.Detail);
    }

    [Fact]
    public void VerifiedModReleaseWithUnknownGameBuildStaysBlocked()
    {
        using var temp = new TempDir();
        var game = CreateGame(GameCompatibility.Unknown, steamRunning: true);
        var mod = CreateMod(temp);
        mod = new ModInstallation
        {
            Compatibility = mod.Compatibility,
            RootPath = mod.RootPath,
            DllPath = mod.DllPath,
            SettingsPath = mod.SettingsPath,
            Version = mod.Version,
            VersionVerified = true,
            DllSha256 = OfficialModRelease.DllSha256
        };

        var result = new ModCompatibilityService().Evaluate(game, mod);

        Assert.Equal(MultiplayerCompatibilityState.CompatibilityUnknown, result.State);
        Assert.False(result.CanLaunch);
        Assert.DoesNotContain("Verified compatible", result.Title);
    }

    [Fact]
    public void VerifiedModReleaseWithVerifiedSupportedGameBuildAllowsLaunch()
    {
        using var temp = new TempDir();
        var game = CreateGame(GameCompatibility.Supported, steamRunning: true);
        var mod = CreateMod(temp);
        mod = new ModInstallation
        {
            Compatibility = mod.Compatibility,
            RootPath = mod.RootPath,
            DllPath = mod.DllPath,
            SettingsPath = mod.SettingsPath,
            Version = mod.Version,
            VersionVerified = true,
            DllSha256 = OfficialModRelease.DllSha256
        };

        var result = new ModCompatibilityService().Evaluate(game, mod);

        Assert.Equal(MultiplayerCompatibilityState.Compatible, result.State);
        Assert.True(result.CanLaunch);
        Assert.Equal("Compatible", result.Title);
    }

    [Fact]
    public void MissingSteamManifestMakesCompatibilityUnknownRatherThanUnsupported()
    {
        using var temp = new TempDir();
        var game = CreateGame(
            GameCompatibility.Unknown,
            versionKnown: true,
            version: "1.06",
            steamRunning: true,
            manifestFound: false);
        var mod = CreateMod(temp);

        var result = new ModCompatibilityService().Evaluate(game, mod);

        Assert.Equal(MultiplayerCompatibilityState.CompatibilityUnknown, result.State);
        Assert.Equal("Compatibility unknown", result.Title);
        Assert.Contains("actual game build could not be verified", result.Detail);
        Assert.Contains("Standalone executable launch may still be available", result.Detail);
    }

    [Fact]
    public void UnknownExecutableVersionMakesCompatibilityUnknown()
    {
        using var temp = new TempDir();
        var game = CreateGame(
            GameCompatibility.Unknown,
            versionKnown: false,
            version: null,
            steamRunning: true,
            manifestFound: true);
        var mod = CreateMod(temp);

        var result = new ModCompatibilityService().Evaluate(game, mod);

        Assert.Equal(MultiplayerCompatibilityState.CompatibilityUnknown, result.State);
        Assert.Contains("actual game build could not be verified", result.Detail);
    }

    private static GameInstallation CreateGame(
        GameCompatibility compatibility,
        bool versionKnown = true,
        string? version = "1.06",
        bool steamRunning = false,
        bool manifestFound = true) => new()
    {
        Compatibility = compatibility,
        InstallationStatus = GameInstallationStatus.ReadyToLaunch,
        ExecutableExists = true,
        ExecutableValid = true,
        VersionKnown = versionKnown,
        DetectedVersion = version,
        BuildTrust = compatibility switch
        {
            GameCompatibility.Supported => GameBuildTrust.VerifiedSupported,
            GameCompatibility.Unsupported => GameBuildTrust.VerifiedUnsupported,
            _ => GameBuildTrust.Unknown
        },
        GameBuildLabel = compatibility switch
        {
            GameCompatibility.Supported => "Steam 1.06 (test)",
            GameCompatibility.Unsupported => "Steam build 1.5 (test)",
            _ => null
        },
        SteamManifestFound = manifestFound,
        SteamRunning = steamRunning
    };

    private static ModInstallation CreateMod(TempDir temp)
    {
        var dll = temp.File("sekiro_coop.dll");
        File.WriteAllText(dll, "test mod");
        return new ModInstallation
        {
            Compatibility = ModCompatibility.Compatible,
            RootPath = temp.Path,
            DllPath = dll,
            SettingsPath = temp.File("sekiro_coop_settings.ini"),
            Version = "1.0.11-beta"
        };
    }
}
