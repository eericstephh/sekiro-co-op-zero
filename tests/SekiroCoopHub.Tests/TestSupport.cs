using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Tests;

internal sealed class TestLogger : IAppLogger
{
    public string LogDirectory => Path.GetTempPath();
    public string CurrentLogFile => Path.Combine(LogDirectory, "sekirohub-test.log");
    public event EventHandler<LogEntry>? EntryWritten { add { } remove { } }
    public void Log(AppLogLevel level, string category, string message, Exception? exception = null) { }
    public void Debug(string category, string message) { }
    public void Info(string category, string message) { }
    public void Warn(string category, string message, Exception? exception = null) { }
    public void Error(string category, string message, Exception? exception = null) { }
    public IReadOnlyList<LogEntry> Snapshot(int maximum = 2000) => Array.Empty<LogEntry>();
}

internal sealed class FixedVersionDetector : IGameVersionDetector
{
    private readonly GameVersionEvidence _evidence;

    public FixedVersionDetector(GameVersionEvidence evidence)
    {
        _evidence = evidence;
    }

    public GameVersionEvidence Inspect(string? executablePath) => _evidence;
}

internal sealed class FixedBuildVerifier : IGameBuildVerifier
{
    private readonly GameBuildEvidence _evidence;

    public FixedBuildVerifier(GameBuildEvidence evidence)
    {
        _evidence = evidence;
    }

    public GameBuildEvidence Verify(string? executablePath, string? steamBuildId) => _evidence;
}

internal sealed class RecordingProcessStarter : IProcessStarter
{
    public List<ProcessStartRequest> Requests { get; } = new();
    public ProcessStartOutcome Result { get; set; } = ProcessStartOutcome.Success(4242);

    public ProcessStartOutcome Start(ProcessStartRequest request)
    {
        Requests.Add(request);
        return Result;
    }
}

internal sealed class FakeGameProcessQuery : IGameProcessQuery
{
    public Dictionary<string, List<int>> NamedProcesses { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<int> RunningProcessIds { get; } = new();

    public Queue<IReadOnlyList<int>> FindProcessIdsSequence { get; } = new();

    public IReadOnlyList<int> FindProcessIds(string processName)
    {
        if (FindProcessIdsSequence.Count > 0)
        {
            return FindProcessIdsSequence.Dequeue();
        }

        return NamedProcesses.TryGetValue(processName, out var ids) ? ids : Array.Empty<int>();
    }

    public bool IsProcessRunning(int processId) => RunningProcessIds.Contains(processId);
}

internal sealed class FakeProcessRunner : IProcessRunner
{
    public FakeManagedProcess Process { get; set; } = new();
    public List<ProcessStartRequest> Requests { get; } = new();
    public Exception? StartException { get; set; }

    public IManagedProcess Start(ProcessStartRequest request, bool redirectOutput)
    {
        Requests.Add(request);
        if (StartException is not null)
        {
            throw StartException;
        }

        return Process;
    }
}

internal sealed class FakeManagedProcess : IManagedProcess
{
    public int Id { get; set; } = 5555;
    public bool HasExited { get; set; }
    public int ExitCode { get; set; }
    public string StandardOutput { get; set; } = string.Empty;
    public string StandardError { get; set; } = string.Empty;
    public bool Disposed { get; private set; }

    public Task<string> ReadStandardOutputAsync(CancellationToken cancellationToken) =>
        HasExited ? Task.FromResult(StandardOutput) : Pending(cancellationToken);

    public Task<string> ReadStandardErrorAsync(CancellationToken cancellationToken) =>
        HasExited ? Task.FromResult(StandardError) : Pending(cancellationToken);

    public void Dispose() => Disposed = true;

    private static Task<string> Pending(CancellationToken cancellationToken)
    {
        var source = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (cancellationToken.CanBeCanceled)
        {
            cancellationToken.Register(() => source.TrySetCanceled(cancellationToken));
        }

        return source.Task;
    }
}

internal sealed class FixedMe3Locator : IMe3Locator
{
    private readonly Me3Resolution _resolution;

    public FixedMe3Locator(string? path)
    {
        _path = path;
        _resolution = string.IsNullOrWhiteSpace(path)
            ? Me3Resolution.NotFound("me3 executable not found.")
            : new Me3Resolution(
                Me3TrustState.ConfiguredValid,
                path,
                Me3DiscoverySource.ConfiguredPath,
                new[] { new Me3Candidate(path!, Me3DiscoverySource.ConfiguredPath, true, "Executable file validated.") },
                $"Configured me3 path validated: {path}");
    }

    private readonly string? _path;

    public Me3Resolution Resolve(string? configuredPath) => _resolution;
}

internal sealed class StubModInstallationService : IModInstallationService
{
    public string ProfilePath { get; set; } = "launcher-sekiro-coop.me3";

    public Task<ModInstallation> InspectAsync(
        string? modRoot,
        GameInstallation game,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("InspectAsync is not used by launch tests.");

    public Task<ModInstallation> InstallFromZipAsync(string zipPath, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("InstallFromZipAsync is not used by launch tests.");

    public Task<IReadOnlyList<InstalledModVersion>> ListInstalledAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<InstalledModVersion>>(Array.Empty<InstalledModVersion>());

    public Task<string> EnsureLauncherProfileAsync(
        ModInstallation mod,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(ProfilePath);
}

internal sealed class ThrowingModInstallationService : IModInstallationService
{
    public Task<ModInstallation> InspectAsync(
        string? modRoot,
        GameInstallation game,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("InspectAsync must not be called during validation-only tests.");

    public Task<ModInstallation> InstallFromZipAsync(string zipPath, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("InstallFromZipAsync must not be called during validation-only tests.");

    public Task<IReadOnlyList<InstalledModVersion>> ListInstalledAsync(
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("ListInstalledAsync must not be called during validation-only tests.");

    public Task<string> EnsureLauncherProfileAsync(
        ModInstallation mod,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("EnsureLauncherProfileAsync must not be called during validation-only tests.");
}

internal static class TestFiles
{
    public static void WriteMinimalExecutable(string path) => WriteMinimalPe(path, isDll: false);

    public static void WriteMinimalDll(string path) => WriteMinimalPe(path, isDll: true);

    public static byte[] MinimalExecutableBytes() => MinimalPeBytes(isDll: false);

    public static byte[] MinimalDllBytes() => MinimalPeBytes(isDll: true);

    public static byte[] MinimalExeBytes() => MinimalPeBytes(isDll: false);

    public static byte[] Utf8(string value) => System.Text.Encoding.UTF8.GetBytes(value);

    public static string CreateZip(string path, params (string Name, byte[] Content)[] entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var archive = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var (name, content) in entries)
        {
            var entry = archive.CreateEntry(name);
            using var stream = entry.Open();
            stream.Write(content);
        }

        return path;
    }

    private static void WriteMinimalPe(string path, bool isDll) =>
        File.WriteAllBytes(path, MinimalPeBytes(isDll));

    private static byte[] MinimalPeBytes(bool isDll)
    {
        var bytes = new byte[512];
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        BitConverter.GetBytes(0x80).CopyTo(bytes, 0x3C);
        bytes[0x80] = (byte)'P';
        bytes[0x81] = (byte)'E';
        bytes[0x82] = 0;
        bytes[0x83] = 0;
        // COFF characteristics at PE signature + 4 (file header) + 18.
        var characteristics = isDll ? (ushort)0x2102 : (ushort)0x0102;
        BitConverter.GetBytes(characteristics).CopyTo(bytes, 0x80 + 4 + 18);
        return bytes;
    }

    public static string Sha256OfFile(string path) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
}

internal sealed class FixedGameBuildCatalogProvider : IGameBuildCatalogProvider
{
    private readonly GameBuildCatalogStatus _status;

    public FixedGameBuildCatalogProvider(GameBuildCatalogStatus status)
    {
        _status = status;
    }

    public GameBuildCatalogStatus Load() => _status;
}

internal sealed class FixedModReleaseCatalogProvider : IModReleaseCatalogProvider
{
    private readonly ModReleaseCatalog? _catalog;

    public FixedModReleaseCatalogProvider(ModReleaseCatalog? catalog)
    {
        _catalog = catalog;
    }

    public ModReleaseCatalog? Load() => _catalog;
}

internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "sekirohub-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort; temporary test data is never important.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
