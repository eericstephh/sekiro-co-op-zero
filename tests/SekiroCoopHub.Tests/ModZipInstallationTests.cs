using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;
using SekiroCoopHub.ModIntegration;

namespace SekiroCoopHub.Tests;

public sealed class ModZipInstallationTests
{
    private static ModInstallationService CreateService(TempDir temp, ModReleaseCatalog? catalog = null) =>
        new(
            new AppPaths(Path.Combine(temp.Path, "roaming"), Path.Combine(temp.Path, "local")),
            new TestLogger(),
            new ModReleaseVerifier(new FixedModReleaseCatalogProvider(catalog), new TestLogger()),
            new ModPackageVerifier(new FixedModReleaseCatalogProvider(catalog), new TestLogger()));

    private static string ModsDirectory(TempDir temp) =>
        Path.Combine(temp.Path, "local", "mods");

    [Fact]
    public async Task RootLevelPackageIsInstalledWithAllItsFiles()
    {
        using var temp = new TempDir();
        var zip = TestFiles.CreateZip(
            temp.File("release.zip"),
            (AppConstants.ModDllName, TestFiles.MinimalDllBytes()),
            ("LICENSE.txt", TestFiles.Utf8("license")),
            ("plugins/extra.txt", TestFiles.Utf8("extra")));

        var result = await CreateService(temp).InstallFromZipAsync(zip);

        Assert.NotNull(result.RootPath);
        Assert.Equal(ModCompatibility.Unverified, result.Compatibility);
        Assert.True(File.Exists(Path.Combine(result.RootPath!, AppConstants.ModDllName)));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "LICENSE.txt")));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "plugins", "extra.txt")));
        AssertNoTemporaryFolders(temp);
    }

    [Fact]
    public async Task NestedPackagePreservesRequiredZipRootFiles()
    {
        using var temp = new TempDir();
        var zip = TestFiles.CreateZip(
            temp.File("release.zip"),
            ($"SekiroTogether/{AppConstants.ModDllName}", TestFiles.MinimalDllBytes()),
            ("SekiroTogether/README.md", TestFiles.Utf8("readme")),
            ("LICENSE.txt", TestFiles.Utf8("root license")));

        var result = await CreateService(temp).InstallFromZipAsync(zip);

        Assert.NotNull(result.RootPath);
        Assert.True(File.Exists(Path.Combine(result.RootPath!, AppConstants.ModDllName)));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "README.md")));
        Assert.True(File.Exists(Path.Combine(result.RootPath!, "LICENSE.txt")));
        AssertNoTemporaryFolders(temp);
    }

    [Fact]
    public async Task ZipWithoutDllIsRejectedWithoutCreatingAnInstall()
    {
        using var temp = new TempDir();
        var zip = TestFiles.CreateZip(
            temp.File("release.zip"),
            ("README.md", TestFiles.Utf8("no dll here")));

        var result = await CreateService(temp).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Null(result.RootPath);
        Assert.Contains(result.Issues, i => i.Code == "zip-no-dll");
        Assert.Empty(InstalledFolders(temp));
        AssertNoTemporaryFolders(temp);
    }

    [Fact]
    public async Task DuplicateDllsAreRejectedAsAmbiguous()
    {
        using var temp = new TempDir();
        var zip = TestFiles.CreateZip(
            temp.File("release.zip"),
            ($"package-a/{AppConstants.ModDllName}", TestFiles.MinimalDllBytes()),
            ($"package-b/{AppConstants.ModDllName}", TestFiles.MinimalDllBytes()));

        var result = await CreateService(temp).InstallFromZipAsync(zip);

        Assert.Equal(ModCompatibility.Incomplete, result.Compatibility);
        Assert.Null(result.RootPath);
        Assert.Contains(result.Issues, i => i.Code == "zip-ambiguous-dll");
        Assert.Empty(InstalledFolders(temp));
        AssertNoTemporaryFolders(temp);
    }

    [Fact]
    public async Task MaliciousArchivePathIsRejectedAndWritesNothingOutsideTheStagingArea()
    {
        using var temp = new TempDir();
        var zip = TestFiles.CreateZip(
            temp.File("release.zip"),
            ("../escaped.txt", TestFiles.Utf8("escape")),
            (AppConstants.ModDllName, TestFiles.MinimalDllBytes()));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(temp).InstallFromZipAsync(zip));

        Assert.Contains("unsafe path", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(temp.File("escaped.txt")));
        Assert.False(File.Exists(Path.Combine(ModsDirectory(temp), "escaped.txt")));
        Assert.Empty(InstalledFolders(temp));
        AssertNoTemporaryFolders(temp);
    }

    [Fact]
    public async Task CorruptArchiveFailsCleanlyWithoutLeavingTemporaryFolders()
    {
        using var temp = new TempDir();
        var zip = temp.File("broken.zip");
        await File.WriteAllTextAsync(zip, "this is not a zip archive");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(temp).InstallFromZipAsync(zip));

        Assert.Empty(InstalledFolders(temp));
        AssertNoTemporaryFolders(temp);
    }

    [Fact]
    public async Task InstallingTwiceKeepsBothFoldersAndDoesNotOverwriteUnrelatedFiles()
    {
        using var temp = new TempDir();
        Directory.CreateDirectory(ModsDirectory(temp));
        var marker = Path.Combine(ModsDirectory(temp), "keep-me.txt");
        await File.WriteAllTextAsync(marker, "unrelated");
        var zip = TestFiles.CreateZip(
            temp.File("release.zip"),
            (AppConstants.ModDllName, TestFiles.MinimalDllBytes()),
            ("LICENSE.txt", TestFiles.Utf8("license")));

        var service = CreateService(temp);
        var first = await service.InstallFromZipAsync(zip);
        var second = await service.InstallFromZipAsync(zip);

        Assert.NotNull(first.RootPath);
        Assert.NotNull(second.RootPath);
        Assert.NotEqual(first.RootPath, second.RootPath);
        Assert.True(File.Exists(Path.Combine(first.RootPath!, AppConstants.ModDllName)));
        Assert.True(File.Exists(Path.Combine(second.RootPath!, AppConstants.ModDllName)));
        Assert.Equal("unrelated", await File.ReadAllTextAsync(marker));
        Assert.Equal(2, InstalledFolders(temp).Count);
    }

    private static List<string> InstalledFolders(TempDir temp)
    {
        var root = ModsDirectory(temp);
        return Directory.Exists(root)
            ? Directory.EnumerateDirectories(root)
                .Where(d => !Path.GetFileName(d).StartsWith('.'))
                .ToList()
            : new List<string>();
    }

    private static void AssertNoTemporaryFolders(TempDir temp)
    {
        var root = ModsDirectory(temp);
        if (!Directory.Exists(root))
        {
            return;
        }

        Assert.DoesNotContain(
            Directory.EnumerateDirectories(root),
            d => Path.GetFileName(d).StartsWith(".installing-", StringComparison.Ordinal) ||
                 Path.GetFileName(d).StartsWith(".assembling-", StringComparison.Ordinal));
    }
}
