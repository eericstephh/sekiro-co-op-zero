using Microsoft.Win32;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class WindowsMe3CandidateProvider : IMe3CandidateProvider
{
    public IReadOnlyList<Me3InstallLocation> Discover()
    {
        var candidates = new List<Me3InstallLocation>();

        try
        {
            // A portable copy shipped next to SekiroCoopZero.exe (the release ZIP layout).
            var bundled = Path.Combine(AppContext.BaseDirectory, "me3", "bin", "me3.exe");
            candidates.Add(new Me3InstallLocation(bundled, Me3DiscoverySource.BundledFolder));
        }
        catch (Exception)
        {
            // Failing base-directory lookups must not break resolution.
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\me3");
            if (key?.GetValue("Install_Dir") is string installDir && !string.IsNullOrWhiteSpace(installDir))
            {
                candidates.Add(new Me3InstallLocation(
                    Path.Combine(installDir, "me3.exe"), Me3DiscoverySource.Registry));
            }
        }
        catch (Exception)
        {
            // Registry probing is best effort and never trusted on its own.
        }

        try
        {
            var local = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "me3",
                "me3.exe");
            candidates.Add(new Me3InstallLocation(local, Me3DiscoverySource.LocalPrograms));
        }
        catch (Exception)
        {
            // Failing environment lookups must not break resolution.
        }

        var pathValue = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in pathValue.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                candidates.Add(new Me3InstallLocation(
                    Path.Combine(directory.Trim(), "me3.exe"), Me3DiscoverySource.PathEnvironment));
            }
            catch (ArgumentException)
            {
                // Ignore malformed PATH entries.
            }
        }

        return candidates;
    }
}
