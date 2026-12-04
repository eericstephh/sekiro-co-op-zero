using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;
using SekiroCoopHub.ModIntegration;

namespace SekiroCoopHub.Tests;

public sealed class ModInstallationDetectionTests
{
    private static ModInstallationService CreateService(TempDir temp, ModReleaseCatalog? catalog = null) =>
        new(
            new AppPaths(Path.Combine(temp.Path, "roaming"), Path.Combine(temp.Path, "local")),
            new TestLogger(),
            new ModReleaseVerifier(new FixedModReleaseCatalogProvider(catalog), new TestLogger()),
            new ModPackageVerifier(new FixedModReleaseCatalogProvider(catalog), new TestLogger()));

    [Fact]
    public async Task MissingFolderIsReportedAsNotFoundNotCompatible()
    {
        using var temp = new TempDir();
        var service = CreateService(temp);

        var result = await service.InspectAsync(null, new GameInstallation());

        Assert.Equal(ModCompatibility.NotFound, result.Compatibility);
        Assert.Null(result.RootPath);
        Assert.Contains(result.Issues, i => i.Code == "mod-not-configured");
    }

    [Fact]
    public async Task FolderWithoutDllIsIncomplete()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "mod");
        Directory.CreateDirectory(root);
        var service = CreateService(temp);

        var result = await service.InspectAsync(root, new GameInstallation());

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Contains(result.Issues, i => i.Code == "dll-missing");
        Assert.False(result.DllDetected);
    }

    [Fact]
    public async Task DllNamedFileThatIsNotAValidDllIsNotPresentedAsCompatible()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "mod");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, AppConstants.ModDllName), "not a real DLL");
        var service = CreateService(temp);

        var result = await service.InspectAsync(root, new GameInstallation());

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.True(result.DllDetected);
        Assert.False(result.DllStructurallyValid);
        Assert.False(result.VersionVerified);
        Assert.Contains(result.Issues, i => i.Code == "dll-invalid");
    }

    [Fact]
    public async Task StructurallyValidDllWithoutTrustedReleaseStaysUnverified()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "mod");
        Directory.CreateDirectory(root);
        TestFiles.WriteMinimalDll(Path.Combine(root, AppConstants.ModDllName));
        var service = CreateService(temp);

        var result = await service.InspectAsync(root, new GameInstallation());

        Assert.Equal(ModCompatibility.Unverified, result.Compatibility);
        Assert.True(result.DllDetected);
        Assert.True(result.DllStructurallyValid);
        Assert.False(result.VersionIdentified);
        Assert.False(result.VersionVerified);
        Assert.Contains(result.Issues, i => i.Code == "release-unverified");
        Assert.Contains(result.Issues, i => i.Code == "version-unknown");
        Assert.Contains(result.Issues, i => i.Code == "ini-missing");
        Assert.Contains("No trusted Sekiro Co-op release catalog", result.ReleaseVerificationDetail);
    }

    [Fact]
    public async Task TrustedCatalogEntryWithMatchingSha256VerifiesTheRelease()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "mod");
        Directory.CreateDirectory(root);
        var dll = Path.Combine(root, AppConstants.ModDllName);
        TestFiles.WriteMinimalDll(dll);
        var catalog = new ModReleaseCatalog
        {
            CatalogVersion = "test-catalog",
            Releases = new[]
            {
                new ModReleaseEntry("9.9.9-test", TestFiles.Sha256OfFile(dll), "synthetic test release")
            }
        };
        var service = CreateService(temp, catalog);

        var result = await service.InspectAsync(root, new GameInstallation());

        Assert.Equal(ModCompatibility.Compatible, result.Compatibility);
        Assert.True(result.VersionVerified);
        Assert.False(result.VersionIdentified);
        Assert.Equal("9.9.9-test", result.Version);
        Assert.DoesNotContain(result.Issues, i => i.Code == "release-unverified");
        Assert.Contains("synthetic test release", result.ReleaseVerificationDetail);
    }

    [Fact]
    public async Task CatalogEntryWithDifferentSha256DoesNotVerifyTheRelease()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "mod");
        Directory.CreateDirectory(root);
        TestFiles.WriteMinimalDll(Path.Combine(root, AppConstants.ModDllName));
        var catalog = new ModReleaseCatalog
        {
            Releases = new[]
            {
                new ModReleaseEntry("9.9.9-test", new string('A', 64), "unrelated release")
            }
        };
        var service = CreateService(temp, catalog);

        var result = await service.InspectAsync(root, new GameInstallation());

        Assert.Equal(ModCompatibility.Unverified, result.Compatibility);
        Assert.False(result.VersionVerified);
        Assert.Contains("does not match", result.ReleaseVerificationDetail);
    }

    [Fact]
    public async Task CatalogEntriesWithMalformedHashesAreIgnored()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "mod");
        Directory.CreateDirectory(root);
        TestFiles.WriteMinimalDll(Path.Combine(root, AppConstants.ModDllName));
        var catalog = new ModReleaseCatalog
        {
            Releases = new[]
            {
                new ModReleaseEntry("9.9.9-test", "not-a-hash", "malformed entry")
            }
        };
        var service = CreateService(temp, catalog);

        var result = await service.InspectAsync(root, new GameInstallation());

        Assert.Equal(ModCompatibility.Unverified, result.Compatibility);
        Assert.Contains("no usable SHA-256 entries", result.ReleaseVerificationDetail);
    }

    [Fact]
    public async Task ExistingSettingsFileIsReportedWithoutBeingRewritten()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "mod");
        Directory.CreateDirectory(root);
        TestFiles.WriteMinimalDll(Path.Combine(root, AppConstants.ModDllName));
        var settingsPath = Path.Combine(root, AppConstants.ModSettingsFileName);
        const string original = "# hand written\npassword = keep-me\nunknown_key = 7\n";
        await File.WriteAllTextAsync(settingsPath, original);
        var service = CreateService(temp);

        var result = await service.InspectAsync(root, new GameInstallation());

        Assert.True(result.SettingsFileExists);
        Assert.DoesNotContain(result.Issues, i => i.Code == "ini-missing");
        Assert.Equal(original, await File.ReadAllTextAsync(settingsPath));
    }

    [Fact]
    public async Task GeneratedProfilePointsAtTheDllAndIsNotTheOfficialProfile()
    {
        using var temp = new TempDir();
        var root = Path.Combine(temp.Path, "mod");
        Directory.CreateDirectory(root);
        TestFiles.WriteMinimalDll(Path.Combine(root, AppConstants.ModDllName));
        var service = CreateService(temp);
        var mod = await service.InspectAsync(root, new GameInstallation());

        var profilePath = await service.EnsureLauncherProfileAsync(mod);

        Assert.Equal(Path.Combine(root, AppConstants.ModProfileFileName), profilePath);
        var content = await File.ReadAllTextAsync(profilePath);
        Assert.Contains(AppConstants.ModDllName, content);
        Assert.Contains("sekiro", content);
        Assert.False(File.Exists(Path.Combine(root, "sekiro-coop.me3")));
    }
}
