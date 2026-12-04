using System.Security.Cryptography;
using System.Text.Json;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;
using SekiroCoopHub.ModIntegration;

namespace SekiroCoopHub.Tests;

public sealed class ModPackageVerificationTests
{
    private static ModInstallationService CreateService(TempDir temp, ModReleaseCatalog? catalog) =>
        new(
            new AppPaths(Path.Combine(temp.Path, "roaming"), Path.Combine(temp.Path, "local")),
            new TestLogger(),
            new ModReleaseVerifier(new FixedModReleaseCatalogProvider(catalog), new TestLogger()),
            new ModPackageVerifier(new FixedModReleaseCatalogProvider(catalog), new TestLogger()));

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static (string Zip, ModReleaseCatalog Catalog) BuildPackage(
        TempDir temp,
        bool pinArchive = true,
        bool includeNotices = true,
        bool includeExtraDll = false,
        bool requireMissingNotice = false,
        bool noticesAtRoot = false,
        bool includeExtraExe = false,
        bool includeAlteredHelper = false,
        string version = OfficialModRelease.Version)
    {
        var dll = TestFiles.MinimalDllBytes();
        var license = TestFiles.Utf8("upstream license");
        var prefix = noticesAtRoot ? string.Empty : "sekiro-together/";
        var entries = new List<(string Name, byte[] Content)>
        {
            ($"sekiro-together/{AppConstants.ModDllName}", dll),
            (prefix + "LICENSE.txt", license)
        };
        var required = new List<ModReleaseFile>
        {
            new("LICENSE.txt", Sha(license))
        };

        if (includeNotices)
        {
            var thirdParty = TestFiles.Utf8("third party notices");
            var mit = TestFiles.Utf8("mit non-ai");
            var asl2 = TestFiles.Utf8("asl2 non-ai");
            entries.Add((prefix + "licenses/THIRD-PARTY.txt", thirdParty));
            entries.Add((prefix + "licenses/LICENSE-MIT-NON-AI", mit));
            entries.Add((prefix + "licenses/LICENSE-ASL2-NON-AI", asl2));
            required.Add(new ModReleaseFile("licenses/THIRD-PARTY.txt", Sha(thirdParty)));
            required.Add(new ModReleaseFile("licenses/LICENSE-MIT-NON-AI", Sha(mit)));
            required.Add(new ModReleaseFile("licenses/LICENSE-ASL2-NON-AI", Sha(asl2)));
        }

        if (includeExtraDll)
        {
            entries.Add(("sekiro-together/plugins/unexpected.dll", TestFiles.MinimalDllBytes()));
        }

        if (includeExtraExe)
        {
            entries.Add(("sekiro-together/tool.exe", TestFiles.MinimalExeBytes()));
        }

        if (includeAlteredHelper)
        {
            entries.Add(($"sekiro-together/{OfficialModRelease.HelperExecutableName}",
                TestFiles.MinimalExeBytes()));
        }

        if (requireMissingNotice)
        {
            required.Add(new ModReleaseFile("licenses/MISSING-NOTICE", new string('A', 64)));
        }

        var zip = TestFiles.CreateZip(temp.File("release.zip"), entries.ToArray());
        var entry = new ModReleaseEntry(
            version,
            Sha(dll),
            "synthetic test release",
            pinArchive ? TestFiles.Sha256OfFile(zip) : null,
            "f7ada4353b",
            OfficialModRelease.Provenance,
            "NotSigned",
            dll.Length,
            null,
            required);
        return (zip, new ModReleaseCatalog { CatalogVersion = "test-catalog", Releases = new[] { entry } });
    }

    [Fact]
    public void OfficialReleaseConstantsUseFullPinnedHashes()
    {
        Assert.Equal(64, OfficialModRelease.DllSha256.Length);
        Assert.Equal(64, OfficialModRelease.ZipSha256.Length);
        Assert.True(OfficialModRelease.DllSha256.All(Uri.IsHexDigit));
        Assert.True(OfficialModRelease.ZipSha256.All(Uri.IsHexDigit));
        Assert.Equal(
            "Official release; source commit not publicly available for this binary.",
            OfficialModRelease.Provenance);
        Assert.Equal(4, OfficialModRelease.RequiredFiles.Count);
        Assert.All(OfficialModRelease.RequiredFiles, file => Assert.Equal(64, file.Sha256.Length));
    }

    [Fact]
    public async Task TrustedPackageIsInstalledAsOfficialWithManifestAndNotices()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp);

        var result = await CreateService(temp, catalog).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Compatible, result.Compatibility);
        Assert.True(result.VersionVerified);
        Assert.True(result.ArchiveVerified);
        Assert.Equal(OfficialModRelease.Version, result.Version);
        Assert.Equal(catalog.Releases[0].Sha256, result.DllSha256);
        Assert.Equal(catalog.Releases[0].ArchiveSha256, result.ArchiveSha256);
        Assert.Equal(OfficialModRelease.Provenance, result.ReleaseProvenance);
        Assert.NotNull(result.InstalledUtc);
        Assert.Contains("official release hash verified", result.StatusTitle);
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "LICENSE.txt")));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "licenses", "THIRD-PARTY.txt")));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "licenses", "LICENSE-MIT-NON-AI")));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "licenses", "LICENSE-ASL2-NON-AI")));

        var manifestPath = Path.Combine(result.RootPath!, AppConstants.ModInstallManifestFileName);
        Assert.True(File.Exists(manifestPath));
        var manifest = JsonSerializer.Deserialize<ModInstallManifest>(
            await File.ReadAllTextAsync(manifestPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(manifest);
        Assert.Equal(OfficialModRelease.Provenance, manifest!.Provenance);
        Assert.Equal(catalog.Releases[0].Sha256, manifest.DllSha256);
        Assert.Equal(catalog.Releases[0].ArchiveSha256, manifest.ArchiveSha256);
        Assert.True(manifest.ArchiveVerified);
        Assert.True(manifest.ReleaseVerified);
    }

    [Fact]
    public async Task RezippedOfficialContentIsVerifiedByDllAndNoticesButArchiveFlagStaysFalse()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, pinArchive: false);

        var result = await CreateService(temp, catalog).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Compatible, result.Compatibility);
        Assert.True(result.VersionVerified);
        Assert.False(result.ArchiveVerified);
        Assert.Equal(catalog.Releases[0].Sha256, result.DllSha256);
        Assert.Contains("trusted release", result.ReleaseVerificationDetail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RezippedOfficialContentWithNoticesAbovePackageRootIsVerified()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, pinArchive: false, noticesAtRoot: true);

        var result = await CreateService(temp, catalog).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Compatible, result.Compatibility);
        Assert.True(result.VersionVerified);
        Assert.False(result.ArchiveVerified);
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "LICENSE.txt")));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "licenses", "THIRD-PARTY.txt")));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "licenses", "LICENSE-MIT-NON-AI")));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "licenses", "LICENSE-ASL2-NON-AI")));
    }

    [Fact]
    public async Task UnexpectedExecutableRejectsThePackage()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, includeExtraExe: true);

        var result = await CreateService(temp, catalog).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Null(result.RootPath);
        Assert.Contains(result.Issues, i =>
            i.Message.Contains("unexpected executable", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(InstalledFolders(temp));
    }

    [Fact]
    public async Task AlteredKnownHelperExecutableIsRejected()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, includeAlteredHelper: true);

        var result = await CreateService(temp, catalog).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Null(result.RootPath);
        Assert.Contains(result.Issues, i =>
            i.Message.Contains("unexpected executable", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(InstalledFolders(temp));
    }

    [Fact]
    public async Task PinnedArchiveWithTamperedDllIsRejected()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp);
        var tampered = new ModReleaseCatalog
        {
            CatalogVersion = catalog.CatalogVersion,
            Releases = new[] { catalog.Releases[0] with { Sha256 = new string('B', 64) } }
        };

        var result = await CreateService(temp, tampered).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Null(result.RootPath);
        Assert.Contains(result.Issues, i =>
            i.Message.Contains("altered", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(InstalledFolders(temp));
    }

    [Fact]
    public async Task MissingRequiredNoticeRejectsThePackageWithoutInstallingIt()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, requireMissingNotice: true);

        var result = await CreateService(temp, catalog).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Null(result.RootPath);
        Assert.Contains(result.Issues, i =>
            i.Message.Contains("missing or altered", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(InstalledFolders(temp));
    }

    [Fact]
    public async Task UnexpectedSecondDllRejectsThePackage()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp, includeExtraDll: true);

        var result = await CreateService(temp, catalog).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Null(result.RootPath);
        Assert.Contains(result.Issues, i =>
            i.Message.Contains("unexpected DLL", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(InstalledFolders(temp));
    }

    [Fact]
    public async Task UserProvidedPackageWithoutLicenceIsRejected()
    {
        using var temp = new TempDir();
        var zip = TestFiles.CreateZip(
            temp.File("release.zip"),
            (AppConstants.ModDllName, TestFiles.MinimalDllBytes()));

        var result = await CreateService(temp, null).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Contains(result.Issues, i =>
            i.Message.Contains("LICENSE", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(InstalledFolders(temp));
    }

    [Fact]
    public async Task UserProvidedPackageWithLicenceInstallsAsUnverified()
    {
        using var temp = new TempDir();
        var zip = TestFiles.CreateZip(
            temp.File("release.zip"),
            (AppConstants.ModDllName, TestFiles.MinimalDllBytes()),
            ("LICENSE.txt", TestFiles.Utf8("license")));

        var result = await CreateService(temp, null).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Unverified, result.Compatibility);
        Assert.NotNull(result.RootPath);
        Assert.False(result.VersionVerified);
        Assert.False(result.ArchiveVerified);
        Assert.Contains("User-provided ZIP", result.ReleaseProvenance);
        Assert.True(result.InstalledUtc is not null);
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "LICENSE.txt")));
    }

    [Fact]
    public async Task ListInstalledKeepsEveryVersionAndReportsProvenance()
    {
        using var temp = new TempDir();
        var (zip, catalog) = BuildPackage(temp);
        var service = CreateService(temp, catalog);

        var first = await service.InstallFromZipAsync(zip);
        var second = await service.InstallFromZipAsync(zip);
        var installed = await service.ListInstalledAsync();

        Assert.NotEqual(first.RootPath, second.RootPath);
        Assert.Equal(2, installed.Count);
        Assert.All(installed, version =>
        {
            Assert.True(version.IsOfficialRelease);
            Assert.True(version.HasManifest);
            Assert.Equal(catalog.Releases[0].Sha256, version.DllSha256);
            Assert.Equal(OfficialModRelease.Provenance, version.Provenance);
        });
        Assert.All(installed, version => Assert.True(Directory.Exists(version.RootPath)));
    }

    private static List<string> InstalledFolders(TempDir temp)
    {
        var root = Path.Combine(temp.Path, "local", "mods");
        return Directory.Exists(root)
            ? Directory.EnumerateDirectories(root)
                .Where(d => !Path.GetFileName(d).StartsWith('.'))
                .ToList()
            : new List<string>();
    }
}
