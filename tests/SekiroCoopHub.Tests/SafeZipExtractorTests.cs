using System.IO.Compression;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Tests;

public sealed class SafeZipExtractorTests
{
    [Fact]
    public void ExtractsRegularEntries()
    {
        using var temp = new TempDir();
        var zipPath = temp.File("release.zip");
        CreateZip(zipPath, ("sekiro_coop.dll", "fake dll"), ("LICENSE.txt", "MIT"));
        var destination = temp.File("out");

        SafeZipExtractor.ExtractToDirectory(zipPath, destination);

        Assert.Equal("fake dll", File.ReadAllText(Path.Combine(destination, "sekiro_coop.dll")));
        Assert.True(File.Exists(Path.Combine(destination, "LICENSE.txt")));
    }

    [Fact]
    public void RejectsParentDirectoryTraversal()
    {
        using var temp = new TempDir();
        var zipPath = temp.File("evil.zip");
        CreateZip(zipPath, ("../escaped.txt", "escape"));

        Assert.Throws<InvalidDataException>(() =>
            SafeZipExtractor.ExtractToDirectory(zipPath, temp.File("out")));
        Assert.False(File.Exists(temp.File("escaped.txt")));
    }

    [Fact]
    public void RejectsAbsoluteEntryPaths()
    {
        using var temp = new TempDir();
        var zipPath = temp.File("evil.zip");
        CreateZip(zipPath, ("C:/windows/system32/bad.txt", "escape"));

        Assert.Throws<InvalidDataException>(() =>
            SafeZipExtractor.ExtractToDirectory(zipPath, temp.File("out")));
    }

    [Fact]
    public void RejectsArchiveLargerThanBudget()
    {
        using var temp = new TempDir();
        var zipPath = temp.File("large.zip");
        CreateZip(zipPath, ("big.txt", new string('x', 2048)));

        Assert.Throws<InvalidDataException>(() =>
            SafeZipExtractor.ExtractToDirectory(zipPath, temp.File("out"), maximumTotalBytes: 100));
    }

    private static void CreateZip(string path, params (string Name, string Content)[] entries)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var entry in entries)
        {
            var item = archive.CreateEntry(entry.Name);
            using var writer = new StreamWriter(item.Open());
            writer.Write(entry.Content);
        }
    }
}
