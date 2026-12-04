using System.Diagnostics;
using System.Text;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Infrastructure.Logging;

public sealed class FileLogger : IAppLogger, IDisposable
{
    private const long MaxFileBytes = 10L * 1024 * 1024;
    private readonly object _sync = new();
    private readonly LinkedList<LogEntry> _recent = new();
    private readonly AppPaths _paths;
    private StreamWriter? _writer;
    private DateOnly _writerDate;
    private string _currentFile = string.Empty;
    private bool _disposed;

    public FileLogger(AppPaths paths)
    {
        _paths = paths;
        Directory.CreateDirectory(_paths.LogDirectory);
        _currentFile = BuildPath(DateOnly.FromDateTime(DateTime.Now));
        _writerDate = DateOnly.FromDateTime(DateTime.Now);
        OpenWriter();
    }

    public string LogDirectory => _paths.LogDirectory;
    public string CurrentLogFile
    {
        get
        {
            lock (_sync)
            {
                return _currentFile;
            }
        }
    }

    public event EventHandler<LogEntry>? EntryWritten;

    public void Log(AppLogLevel level, string category, string message, Exception? exception = null)
    {        var entry = new LogEntry(
            DateTimeOffset.Now,
            level,
            string.IsNullOrWhiteSpace(category) ? "App" : category,
            LogSanitizer.Redact(message),
            exception is null ? null : LogSanitizer.Redact(exception.ToString()));

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _recent.AddLast(entry);
            while (_recent.Count > 2000)
            {
                _recent.RemoveFirst();
            }

            try
            {
                EnsureWriter();
                _writer?.WriteLine(entry.FormatLine());
                _writer?.Flush();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"Sekiro Co-op Zero logger failure: {ex.Message}");
            }
        }

        try
        {
            EntryWritten?.Invoke(this, entry);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Log subscriber failure: {ex.Message}");
        }
    }

    public void Debug(string category, string message) => Log(AppLogLevel.Debug, category, message);
    public void Info(string category, string message) => Log(AppLogLevel.Information, category, message);
    public void Warn(string category, string message, Exception? exception = null) => Log(AppLogLevel.Warning, category, message, exception);
    public void Error(string category, string message, Exception? exception = null) => Log(AppLogLevel.Error, category, message, exception);

    public IReadOnlyList<LogEntry> Snapshot(int maximum = 2000)
    {
        lock (_sync)
        {
            return _recent.Reverse().Take(Math.Max(1, maximum)).Reverse().ToList();
        }
    }

    private void EnsureWriter()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (_writer is null || _writerDate != today || _writer.BaseStream.Length >= MaxFileBytes)
        {
            CloseWriter();
            _writerDate = today;
            _currentFile = BuildPath(today);
            OpenWriter();
        }
    }

    private string BuildPath(DateOnly day)
    {
        var basePath = Path.Combine(_paths.LogDirectory, $"launcher-{day:yyyyMMdd}.log");
        if (!File.Exists(basePath) || new FileInfo(basePath).Length < MaxFileBytes)
        {
            return basePath;
        }

        for (var i = 1; i < 100; i++)
        {
            var candidate = Path.Combine(_paths.LogDirectory, $"launcher-{day:yyyyMMdd}-{i:00}.log");
            if (!File.Exists(candidate) || new FileInfo(candidate).Length < MaxFileBytes)
            {
                return candidate;
            }
        }

        return Path.Combine(_paths.LogDirectory, $"launcher-{day:yyyyMMdd}-overflow.log");
    }

    private void OpenWriter()
    {
        Directory.CreateDirectory(_paths.LogDirectory);
        var stream = new FileStream(_currentFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = false };
    }

    private void CloseWriter()
    {
        try
        {
            _writer?.Dispose();
        }
        catch (Exception)
        {
            // Logging must never take the application down.
        }

        _writer = null;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CloseWriter();
        }
    }
}
