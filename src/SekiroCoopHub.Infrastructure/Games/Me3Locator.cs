using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class Me3Locator : IMe3Locator
{
    private readonly IMe3CandidateProvider _provider;
    private readonly IAppLogger _logger;

    public Me3Locator(IMe3CandidateProvider provider, IAppLogger logger)
    {
        _provider = provider;
        _logger = logger;
    }

    public Me3Resolution Resolve(string? configuredPath)
    {
        var resolution = ResolveCore(configuredPath);
        var message = $"me3 resolution: {resolution.State} ({resolution.Source}) path={resolution.Path ?? "(none)"}";
        if (resolution.State == Me3TrustState.ConfiguredValid)
        {
            _logger.Info("me3", message);
        }
        else
        {
            _logger.Warn("me3", message);
        }

        return resolution;
    }

    private Me3Resolution ResolveCore(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return ResolveConfigured(configuredPath.Trim());
        }

        var candidates = new List<Me3Candidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var location in SafeDiscover())
        {
            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(location.Path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                continue;
            }

            if (!seen.Add(fullPath))
            {
                continue;
            }

            var (valid, detail) = ValidateExecutable(fullPath);
            candidates.Add(new Me3Candidate(fullPath, location.Source, valid, detail));
        }

        var discovered = candidates.FirstOrDefault(c => c.IsValidExecutable);
        if (discovered is null)
        {
            return new Me3Resolution(
                Me3TrustState.NotFound,
                null,
                Me3DiscoverySource.None,
                candidates,
                "me3 executable not found. Install me3 or select me3.exe in Mod Manager.");
        }

        var countNote = candidates.Count(c => c.IsValidExecutable) > 1
            ? $" {candidates.Count(c => c.IsValidExecutable)} candidate paths were found; only an explicitly configured path is trusted."
            : string.Empty;
        return new Me3Resolution(
            Me3TrustState.DiscoveredUnverified,
            discovered.Path,
            discovered.Source,
            candidates,
            $"me3 was discovered at {discovered.Path} ({Describe(discovered.Source)}) but it is not explicitly configured. " +
            $"Confirm this path in Mod Manager before launching.{countNote}");
    }

    private Me3Resolution ResolveConfigured(string configuredPath)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(configuredPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new Me3Resolution(
                Me3TrustState.ConfiguredInvalid,
                configuredPath,
                Me3DiscoverySource.ConfiguredPath,
                new[] { new Me3Candidate(configuredPath, Me3DiscoverySource.ConfiguredPath, false, "The path is not valid.") },
                $"The configured me3 path is not valid: {ex.Message}. Select me3.exe again in Mod Manager.");
        }

        if (!File.Exists(fullPath))
        {
            return new Me3Resolution(
                Me3TrustState.ConfiguredMissing,
                fullPath,
                Me3DiscoverySource.ConfiguredPath,
                new[] { new Me3Candidate(fullPath, Me3DiscoverySource.ConfiguredPath, false, "File not found.") },
                $"The configured me3 path does not exist: {fullPath}. Select me3.exe again in Mod Manager.");
        }

        var (valid, detail) = ValidateExecutable(fullPath);
        if (!valid)
        {
            return new Me3Resolution(
                Me3TrustState.ConfiguredInvalid,
                fullPath,
                Me3DiscoverySource.ConfiguredPath,
                new[] { new Me3Candidate(fullPath, Me3DiscoverySource.ConfiguredPath, false, detail) },
                $"The configured me3 path is not a valid executable ({detail}): {fullPath}. Select me3.exe again in Mod Manager.");
        }

        return new Me3Resolution(
            Me3TrustState.ConfiguredValid,
            fullPath,
            Me3DiscoverySource.ConfiguredPath,
            new[] { new Me3Candidate(fullPath, Me3DiscoverySource.ConfiguredPath, true, detail) },
            $"Configured me3 path validated: {fullPath}");
    }

    private IReadOnlyList<Me3InstallLocation> SafeDiscover()
    {
        try
        {
            return _provider.Discover();
        }
        catch (Exception)
        {
            return Array.Empty<Me3InstallLocation>();
        }
    }

    private static (bool Valid, string Detail) ValidateExecutable(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "The file is not a .exe file.");
        }

        if (!File.Exists(path))
        {
            return (false, "File not found.");
        }

        try
        {
            var info = new FileInfo(path);
            if (info.Length < 64)
            {
                return (false, "The file is too small to be a Windows executable.");
            }

            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[64];
            if (stream.Read(header) != header.Length ||
                header[0] != (byte)'M' ||
                header[1] != (byte)'Z')
            {
                return (false, "The file does not have a Windows executable header.");
            }

            var peOffset = BitConverter.ToInt32(header.Slice(0x3C, 4));
            if (peOffset <= 0 || peOffset > info.Length - 4)
            {
                return (false, "The PE header offset is outside the file.");
            }

            stream.Position = peOffset;
            Span<byte> signature = stackalloc byte[4];
            if (stream.Read(signature) != signature.Length ||
                signature[0] != (byte)'P' ||
                signature[1] != (byte)'E' ||
                signature[2] != 0 ||
                signature[3] != 0)
            {
                return (false, "The file does not contain a valid PE signature.");
            }

            return (true, "Executable file validated.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (false, $"The file could not be read: {ex.Message}");
        }
    }

    private static string Describe(Me3DiscoverySource source) => source switch
    {
        Me3DiscoverySource.Registry => "registry entry",
        Me3DiscoverySource.LocalPrograms => "default install folder",
        Me3DiscoverySource.PathEnvironment => "PATH entry",
        Me3DiscoverySource.BundledFolder => "bundled with the launcher",
        Me3DiscoverySource.ConfiguredPath => "configured path",
        _ => "unknown source"
    };
}
