using System.Diagnostics;
using System.Text;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;
using SekiroCoopHub.ModIntegration.Logging;

namespace SekiroCoopHub.ModIntegration;

public sealed class SessionMonitor : ISessionMonitor
{
    private const int TailBytes = 256 * 1024;
    private readonly AppPaths _paths;
    private readonly IAppLogger _logger;

    public SessionMonitor(AppPaths paths, IAppLogger logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public async Task<SessionSnapshot> GetSnapshotAsync(
        ModInstallation mod,
        CancellationToken cancellationToken = default)
    {
        var (gamePid, me3Running) = FindProcesses();
        var logPath = _paths.ModLogFile;
        var logExists = File.Exists(logPath);
        var lastWrite = logExists ? File.GetLastWriteTimeUtc(logPath) : (DateTime?)null;
        var tail = logExists ? await ReadTailAsync(logPath, cancellationToken).ConfigureAwait(false) : string.Empty;
        var parsed = ModLogParser.Parse(tail);

        var joinCode = await ReadJoinCodeAsync(mod, cancellationToken).ConfigureAwait(false);

        return new SessionSnapshot
        {
            GameProcessRunning = gamePid is not null,
            GameProcessId = gamePid,
            Me3ProcessRunning = me3Running,
            ModLogExists = logExists,
            ModLogLastWriteUtc = lastWrite is null ? null : new DateTimeOffset(lastWrite.Value, TimeSpan.Zero),
            ModLogPath = logPath,
            LastLogLine = parsed.LastLine,
            LastLogLineUtc = parsed.LastLineUtc,
            Peers = parsed.Peers,
            LatestConnection = parsed.LatestConnection is { PeerName: { } name } connection
                ? new PartyPeer(
                    name,
                    connection.Message,
                    connection.TimestampUtc,
                    "mod log",
                    parsed.Peers.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.PingMs)
                : null,
            LocalRole = parsed.LocalRole,
            PeerDepartureReported = parsed.PeerDepartureReported,
            JoinCode = joinCode
        };
    }

    private static (int? GamePid, bool Me3Running) FindProcesses()
    {
        int? gamePid = null;
        var me3 = false;
        foreach (var process in Process.GetProcessesByName("sekiro"))
        {
            gamePid ??= process.Id;
            process.Dispose();
        }

        foreach (var process in Process.GetProcessesByName("me3"))
        {
            me3 = true;
            process.Dispose();
        }

        return (gamePid, me3);
    }

    private static async Task<string> ReadTailAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var start = Math.Max(0, stream.Length - TailBytes);
            stream.Seek(start, SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            if (start > 0)
            {
                var firstNewLine = text.IndexOf('\n');
                if (firstNewLine >= 0)
                {
                    text = text[(firstNewLine + 1)..];
                }
            }

            return text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    private async Task<JoinCodeInfo> ReadJoinCodeAsync(ModInstallation mod, CancellationToken cancellationToken)
    {
        var root = mod.RootPath;
        if (string.IsNullOrWhiteSpace(root))
        {
            return new JoinCodeInfo();
        }

        var path = Path.Combine(root, AppConstants.ModJoinCodeFileName);
        if (!File.Exists(path))
        {
            return new JoinCodeInfo { FilePath = path };
        }

        try
        {
            var raw = (await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)).Trim();
            var written = File.GetLastWriteTimeUtc(path);
            if (raw.Length == 0)
            {
                return new JoinCodeInfo { FilePath = path, WrittenUtc = new DateTimeOffset(written, TimeSpan.Zero) };
            }

            var parsed = EndpointParser.Parse(raw, LauncherSettings.DefaultUdpPort);
            return new JoinCodeInfo
            {
                Raw = raw,
                Address = parsed.Endpoint?.Address.ToString(),
                Port = parsed.Endpoint?.Port ?? 0,
                FilePath = path,
                WrittenUtc = new DateTimeOffset(written, TimeSpan.Zero)
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("SessionMonitor", "Could not read udp_join_code.txt.", ex);
            return new JoinCodeInfo { FilePath = path };
        }
    }
}
