using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SekiroCoopHub.Infrastructure.Games;

internal sealed record SteamLibrary(string RootPath, string CommonPath, string ManifestPath, string? InstallDir, string? BuildId)
{
    public bool ManifestExists => File.Exists(ManifestPath);
}

internal static partial class SteamLocator
{
    public static string? FindSteamRoot()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var key = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view)
                    .OpenSubKey(@"Software\Valve\Steam");
                if (key?.GetValue("SteamPath") is string userPath && Directory.Exists(userPath))
                {
                    return Path.GetFullPath(userPath);
                }
            }
            catch (Exception)
            {
                // Registry probing is best effort.
            }
        }

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view)
                    .OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")
                    ?? RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view).OpenSubKey(@"SOFTWARE\Valve\Steam");
                if (key?.GetValue("InstallPath") is string installPath && Directory.Exists(installPath))
                {
                    return Path.GetFullPath(installPath);
                }
            }
            catch (Exception)
            {
                // Registry probing is best effort.
            }
        }

        var fallback = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        return Directory.Exists(fallback) ? fallback : null;
    }

    public static IReadOnlyList<SteamLibrary> GetLibraries(string? steamRoot)
    {
        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(steamRoot) && Directory.Exists(steamRoot))
        {
            roots.Add(steamRoot);
        }

        var vdfPaths = new List<string>();
        foreach (var root in roots)
        {
            vdfPaths.Add(Path.Combine(root, "steamapps", "libraryfolders.vdf"));
            vdfPaths.Add(Path.Combine(root, "config", "libraryfolders.vdf"));
        }

        foreach (var vdf in vdfPaths.Where(File.Exists))
        {
            try
            {
                var text = File.ReadAllText(vdf);
                foreach (Match match in LibraryPathRegex().Matches(text))
                {
                    var path = UnescapeVdf(match.Groups["path"].Value);
                    if (Directory.Exists(path))
                    {
                        roots.Add(Path.GetFullPath(path));
                    }
                }
            }
            catch (Exception)
            {
                // A broken library file must not hide the primary root.
            }
        }

        var libraries = new List<SteamLibrary>();
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var common = Path.Combine(root, "steamapps", "common");
            var manifest = Path.Combine(root, "steamapps", "appmanifest_814380.acf");
            var installDir = default(string);
            var buildId = default(string);
            if (File.Exists(manifest))
            {
                try
                {
                    var text = File.ReadAllText(manifest);
                    installDir = MatchValue(text, "installdir");
                    buildId = MatchValue(text, "buildid");
                }
                catch (Exception)
                {
                    // Keep the manifest path; the directory may still be valid.
                }
            }

            libraries.Add(new SteamLibrary(root, common, manifest, installDir, buildId));
        }

        return libraries;
    }

    private static string? MatchValue(string text, string key)
    {
        var match = Regex.Match(text, $"\"{Regex.Escape(key)}\"\\s+\"(?<v>[^\"]*)\"", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups["v"].Value : null;
    }

    private static string UnescapeVdf(string value) =>
        value.Replace("\\\\", "\\", StringComparison.Ordinal).Replace("\\\"", "\"", StringComparison.Ordinal);

    [GeneratedRegex("\"path\"\\s+\"(?<path>(?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPathRegex();
}
