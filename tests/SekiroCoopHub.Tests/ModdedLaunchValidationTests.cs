using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;
using SekiroCoopHub.ModIntegration;

namespace SekiroCoopHub.Tests;

public sealed class ModdedLaunchValidationTests
{
    [Fact]
    public async Task UnsupportedVersionIsRefusedAndProfileIsNotWritten()
    {
        using var fixture = new ModLaunchFixture(compatibility: GameCompatibility.Unsupported, version: "1.5.0.0");

        var validation = fixture.Service.Validate(fixture.Mod, fixture.Game, new LauncherSettings());
        var result = await fixture.Service.LaunchAsync(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.False(validation.CanLaunch);
        Assert.Contains("verified as unsupported", validation.Message);
        Assert.Equal(LaunchStatus.Refused, result.Status);
    }

    [Fact]
    public void MissingMe3ExecutableIsRefusedWithInstallGuidance()
    {
        using var fixture = new ModLaunchFixture(compatibility: GameCompatibility.Supported, me3Path: null);

        var validation = fixture.Service.Validate(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.False(validation.CanLaunch);
        Assert.Contains("me3 executable not found", validation.Message);
    }

    [Fact]
    public void MissingModFilesAreRefused()
    {
        using var fixture = new ModLaunchFixture(compatibility: GameCompatibility.Supported);
        fixture.DeleteDll();

        var validation = fixture.Service.Validate(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.False(validation.CanLaunch);
        Assert.Contains("Sekiro Co-op files are missing", validation.Message);
    }

    [Fact]
    public void MissingSessionConfigurationIsRefused()
    {
        using var fixture = new ModLaunchFixture(compatibility: GameCompatibility.Supported);
        fixture.DeleteSettingsIni();

        var validation = fixture.Service.Validate(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.False(validation.CanLaunch);
        Assert.Contains("No Sekiro Co-op session configuration", validation.Message);
    }

    [Fact]
    public void SteamClosedIsRefusedForModdedLaunch()
    {
        using var fixture = new ModLaunchFixture(compatibility: GameCompatibility.Supported, steamRunning: false);

        var validation = fixture.Service.Validate(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.False(validation.CanLaunch);
        Assert.Contains("Steam is not running", validation.Message);
    }

    [Fact]
    public void UnverifiedModReleaseIsRefused()
    {
        using var fixture = new ModLaunchFixture(
            compatibility: GameCompatibility.Supported,
            modCompatibility: ModCompatibility.Unverified);

        var validation = fixture.Service.Validate(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.False(validation.CanLaunch);
        Assert.Contains("Mod release unverified", validation.Message);
        Assert.Contains("trusted catalog", validation.Message);
    }

    [Fact]
    public void CompatibleConfigurationPassesValidation()
    {
        using var fixture = new ModLaunchFixture(compatibility: GameCompatibility.Supported);

        var validation = fixture.Service.Validate(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.True(validation.CanLaunch, validation.Message);
    }

    [Fact]
    public void UnknownGameVersionIsRefusedForModdedLaunch()
    {
        using var fixture = new ModLaunchFixture(compatibility: GameCompatibility.Unknown, versionKnown: false);

        var validation = fixture.Service.Validate(fixture.Mod, fixture.Game, new LauncherSettings());

        Assert.False(validation.CanLaunch);
        Assert.Contains("could not be verified", validation.Message);
    }

    private sealed class ModLaunchFixture : IDisposable
    {
        private readonly TempDir _temp = new();
        private readonly string _dllPath;
        private readonly string _settingsPath;
        private readonly ThrowingModInstallationService _modService = new();

        public ModLaunchFixture(
            GameCompatibility compatibility,
            string version = "1.06",
            bool versionKnown = true,
            bool steamRunning = true,
            string? me3Path = "me3.exe",
            ModCompatibility modCompatibility = ModCompatibility.Compatible)
        {
            var exe = _temp.File("sekiro.exe");
            TestFiles.WriteMinimalExecutable(exe);
            _dllPath = _temp.File("sekiro_coop.dll");
            File.WriteAllText(_dllPath, "dll-placeholder");
            _settingsPath = _temp.File("sekiro_coop_settings.ini");
            File.WriteAllText(_settingsPath, "[SekiroTogether]\n");

            Mod = new ModInstallation
            {
                Compatibility = modCompatibility,
                RootPath = _temp.Path,
                DllPath = _dllPath,
                SettingsPath = _settingsPath,
                Version = "1.0.0"
            };

            Game = new GameInstallation
            {
                InstallationStatus = GameInstallationStatus.ReadyToLaunch,
                Compatibility = compatibility,
                ExecutablePath = exe,
                GameDirectory = _temp.Path,
                ExecutableExists = true,
                ExecutableValid = true,
                VersionKnown = versionKnown,
                DetectedVersion = versionKnown ? version : null,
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
                SteamManifestFound = compatibility == GameCompatibility.Supported,
                SteamRunning = steamRunning
            };

            Service = new GameLaunchService(
                _modService,
                new FixedMe3Locator(me3Path),
                new ModCompatibilityService(),
                new CrackedBuildCompatibilityService(new TestLogger()),
                new FakeProcessRunner(),
                new RecordingProcessStarter(),
                new FakeGameProcessQuery(),
                new TestLogger());
        }

        public ModInstallation Mod { get; }
        public GameInstallation Game { get; }
        public GameLaunchService Service { get; }

        public void DeleteDll() => File.Delete(_dllPath);

        public void DeleteSettingsIni() => File.Delete(_settingsPath);

        public void Dispose() => _temp.Dispose();
    }
}
