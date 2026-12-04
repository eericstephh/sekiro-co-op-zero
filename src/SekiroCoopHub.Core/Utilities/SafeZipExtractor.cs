using System.IO.Compression;

namespace SekiroCoopHub.Core.Utilities;

public static class SafeZipExtractor
{
    public static void ExtractToDirectory(
        string zipPath,
        string destinationDirectory,
        long maximumTotalBytes = 512L * 1024 * 1024,
        int maximumEntries = 5000)
    {
        Directory.CreateDirectory(destinationDirectory);
        var destinationRoot = Path.GetFullPath(destinationDirectory);
        if (!destinationRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            destinationRoot += Path.DirectorySeparatorChar;
        }

        using var archive = ZipFile.OpenRead(zipPath);
        if (archive.Entries.Count > maximumEntries)
        {
            throw new InvalidDataException($"The archive contains more than {maximumEntries} entries.");
        }

        long total = 0;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (name.StartsWith('/') || name.Contains("../", StringComparison.Ordinal) || name == ".." ||
                Path.IsPathRooted(name))
            {
                throw new InvalidDataException($"The archive contains an unsafe path: '{entry.FullName}'.");
            }

            var target = Path.GetFullPath(Path.Combine(destinationRoot, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"The archive entry escapes the destination: '{entry.FullName}'.");
            }

            if (name.EndsWith('/'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            total = checked(total + entry.Length);
            if (total > maximumTotalBytes)
            {
                throw new InvalidDataException("The archive expands beyond the allowed size.");
            }

            var parent = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            entry.ExtractToFile(target, overwrite: false);
        }
    }
}
