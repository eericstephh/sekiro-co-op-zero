using System.Security.Cryptography;
using System.Text.Json;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;
using SekiroCoopHub.ModIntegration;

namespace SekiroCoopHub.Tests;

public sealed class ModInstallationReliabilityTests
{
    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static (string Zip, ModReleaseCatalog Catalog) BuildPackage(
        TempDir temp,
        string version,
        string zipName)
    {
        var dll = TestFiles.MinimalDllBytes();
        var license = TestFiles.Utf8("upstream license");
        var zip = TestFiles.CreateZip(
            temp.File(zipName),
            ($"sekiro-together/{AppConstants.ModDllName}", dll),
            ("sekiro-together/LICENSE.txt", license));
        var entry = new ModReleaseEntry(
            version,
            Sha(dll),
            "synthetic reliability package",
            TestFiles.Sha256OfFile(zip),
            "f7ada4353b",
            OfficialModRelease.Provenance,
            "NotSigned",
            dll.Length,
            null,
            new[] { new ModReleaseFile("LICENSE.txt", Sha(license)) });
        return (zip, new ModReleaseCatalog { CatalogVersion = "reliability-" + version, Releases = new[] { entry } });
    }

    private static (string Zip, ModReleaseCatalog? Catalog) BuildUnverifiedPackage(TempDir temp)
    {
        var zip = TestFiles.CreateZip(
            temp.File("unverified.zip"),
            (AppConstants.ModDllName, TestFiles.MinimalDllBytes()),
            ("LICENSE.txt", TestFiles.Utf8("license")));
        var unrelated = new ModReleaseCatalog
        {
            CatalogVersion = "unrelated",
            Releases = new[]
            {
                new ModReleaseEntry("9.9.9", new string('A', 64), "unrelated entry")
            }
        };
        return (zip, unrelated);
    }

    private static ModInstallationService CreateService(TempDir temp, ModReleaseCatalog? catalog) =>
        new(
            new AppPaths(Path.Combine(temp.Path, "roaming"), Path.Combine(temp.Path, "local")),
            new TestLogger(),
            new ModReleaseVerifier(new FixedModReleaseCatalogProvider(catalog), new TestLogger()),
            new ModPackageVerifier(new FixedModReleaseCatalogProvider(catalog), new TestLogger()));

    [Fact]
    public async Task ReinstallKeepsBothCopiesAndPreviousFiles()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, "1.0.11-beta", "release.zip");
        var service = CreateService(temp, catalog);

        var first = await service.InstallFromZipAsync(zip);
        var second = await service.InstallFromZipAsync(zip);

        Assert.NotEqual(first.RootPath, second.RootPath);
        Assert.All(new[] { first.RootPath!, second.RootPath! }, root =>
        {
            Assert.True(File.Exists(Path.Combine(root, AppConstants.ModDllName)));
            Assert.True(File.Exists(Path.Combine(root, "LICENSE.txt")));
            Assert.True(File.Exists(Path.Combine(root, AppConstants.ModInstallManifestFileName)));
        });

        var installed = await service.ListInstalledAsync();
        Assert.Equal(2, installed.Count);
        Assert.All(installed, version => Assert.True(version.IsOfficialRelease));
    }

    [Fact]
    public async Task SecondVersionInstallsAlongsideAndEitherCanBeSelected()
    {
        using var temp = new TempDir();
        var (zipA, catalogA) = BuildPackage(temp, "1.0.9-beta", "a.zip");
        var (zipB, catalogB) = BuildPackage(temp, "1.0.11-beta", "b.zip");
        var serviceA = CreateService(temp, catalogA);
        var serviceB = CreateService(temp, catalogB);

        var first = await serviceA.InstallFromZipAsync(zipA);
        var second = await serviceB.InstallFromZipAsync(zipB);

        Assert.NotEqual(first.RootPath, second.RootPath);
        Assert.True(Directory.Exists(first.RootPath));
        Assert.True(Directory.Exists(second.RootPath));

        // Selecting either folder is non-destructive and re-inspects cleanly (rollback path).
        var selectedFirst = await serviceB.InspectAsync(first.RootPath, new GameInstallation());
        var selectedSecond = await serviceB.InspectAsync(second.RootPath, new GameInstallation());
        Assert.Equal(first.RootPath, selectedFirst.RootPath);
        Assert.Equal(second.RootPath, selectedSecond.RootPath);
        Assert.Equal(ModCompatibility.Compatible, selectedFirst.Compatibility);
        Assert.Equal(ModCompatibility.Compatible, selectedSecond.Compatibility);
        Assert.True(File.Exists(Path.Combine(first.RootPath!, AppConstants.ModDllName)));
        Assert.True(File.Exists(Path.Combine(second.RootPath!, AppConstants.ModDllName)));
    }

    [Fact]
    public async Task FailedInstallKeepsPreviousInstallAndLeavesNoPartialDestination()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, "1.0.11-beta", "release.zip");
        var service = CreateService(temp, catalog);
        var good = await service.InstallFromZipAsync(zip);
        var corrupt = temp.File("corrupt.zip");
        await File.WriteAllTextAsync(corrupt, "this is not a zip archive");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.InstallFromZipAsync(corrupt));

        var mods = Path.Combine(temp.Path, "local", "mods");
        Assert.Single(
            Directory.EnumerateDirectories(mods),
            d => !Path.GetFileName(d).StartsWith('.'));
        Assert.DoesNotContain(
            Directory.EnumerateDirectories(mods),
            d => Path.GetFileName(d).StartsWith(".installing-") ||
                 Path.GetFileName(d).StartsWith(".assembling-"));
        Assert.True(File.Exists(Path.Combine(good.RootPath!, AppConstants.ModDllName)));
        Assert.Single(await service.ListInstalledAsync());
    }

    [Fact]
    public async Task OrphanedStagingFoldersAreIgnoredAndRecoverySucceeds()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, "1.0.11-beta", "release.zip");
        var service = CreateService(temp, catalog);
        var good = await service.InstallFromZipAsync(zip);
        var mods = Path.Combine(temp.Path, "local", "mods");

        var orphanStaging = Path.Combine(mods, ".installing-abandoned");
        var orphanAssembly = Path.Combine(mods, ".assembling-abandoned");
        Directory.CreateDirectory(orphanStaging);
        Directory.CreateDirectory(orphanAssembly);
        await File.WriteAllTextAsync(Path.Combine(orphanStaging, AppConstants.ModDllName), "partial");

        var second = await service.InstallFromZipAsync(zip);
        var installed = await service.ListInstalledAsync();

        Assert.Equal(2, installed.Count);
        Assert.DoesNotContain(installed, v => v.FolderName.StartsWith('.'));
        Assert.True(File.Exists(Path.Combine(good.RootPath!, AppConstants.ModDllName)));
        Assert.True(File.Exists(Path.Combine(second.RootPath!, AppConstants.ModDllName)));
    }

    [Fact]
    public async Task CorruptManifestIsIgnoredWithoutClaimingProvenance()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildUnverifiedPackage(temp);
        var service = CreateService(temp, catalog);
        var installed = await service.InstallFromZipAsync(zip);
        await File.WriteAllTextAsync(
            Path.Combine(installed.RootPath!, AppConstants.ModInstallManifestFileName),
            "{ \"Version\": \"1.0.11-beta\",");

        var inspected = await service.InspectAsync(installed.RootPath, new GameInstallation());
        var listed = await service.ListInstalledAsync();

        Assert.Equal(ModCompatibility.Unverified, inspected.Compatibility);
        Assert.Null(inspected.InstalledUtc);
        Assert.Null(inspected.ArchiveSha256);
        Assert.Single(listed);
        Assert.False(listed[0].HasManifest);
        Assert.Contains("No trusted release provenance", listed[0].Provenance);
    }

    [Fact]
    public async Task ForgedManifestCannotPromoteUnverifiedDll()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildUnverifiedPackage(temp);
        var service = CreateService(temp, catalog);
        var installed = await service.InstallFromZipAsync(zip);
        var manifest = new ModInstallManifest
        {
            Version = OfficialModRelease.Version,
            DllSha256 = OfficialModRelease.DllSha256,
            Provenance = OfficialModRelease.Provenance,
            ArchiveVerified = true,
            ReleaseVerified = true
        };
        await File.WriteAllTextAsync(
            Path.Combine(installed.RootPath!, AppConstants.ModInstallManifestFileName),
            JsonSerializer.Serialize(manifest));

        var inspected = await service.InspectAsync(installed.RootPath, new GameInstallation());

        Assert.Equal(ModCompatibility.Unverified, inspected.Compatibility);
        Assert.False(inspected.VersionVerified);
        Assert.StartsWith("Unverified package; local install record:", inspected.ReleaseProvenance);
        Assert.NotEqual(OfficialModRelease.DllSha256, inspected.DllSha256);
    }
}
