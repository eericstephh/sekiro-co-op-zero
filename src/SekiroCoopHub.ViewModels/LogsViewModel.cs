using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

public sealed partial class LogsViewModel : PageViewModel
{
    private const int ModTailBytes = 96 * 1024;
    private static readonly string[] Levels = { "All", "DEBUG", "INFO", "WARN", "ERROR", "CRIT" };

    private readonly IAppLogger _appLogger;
    private readonly IAppSettingsStore _settingsStore;
    private readonly IGameDetectionService _gameDetection;
    private readonly IModInstallationService _modInstallation;
    private readonly ISessionMonitor _sessionMonitor;
    private readonly IFileDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly IClipboardService _clipboard;
    private readonly AppPaths _paths;
    private readonly IUiDispatcher _dispatcher;
    private readonly List<LogEntry> _allEntries = new();
    private CancellationTokenSource? _refreshCts;
    private DateTimeOffset? _viewClearedAt;

    public LogsViewModel(
        IAppLogger appLogger,
        IAppSettingsStore settingsStore,
        IGameDetectionService gameDetection,
        IModInstallationService modInstallation,
        ISessionMonitor sessionMonitor,
        IFileDialogService dialogs,
        IShellService shell,
        IClipboardService clipboard,
        AppPaths paths,
        IUiDispatcher dispatcher) : base(appLogger)
    {
        _appLogger = appLogger;
        _settingsStore = settingsStore;
        _gameDetection = gameDetection;
        _modInstallation = modInstallation;
        _sessionMonitor = sessionMonitor;
        _dialogs = dialogs;
        _shell = shell;
        _clipboard = clipboard;
        _paths = paths;
        _dispatcher = dispatcher;
        LevelOptions = Levels;
        SelectedLevel = Levels[0];
        AutoRefresh = true;
        _appLogger.EntryWritten += OnLogEntryWritten;
    }

    public override string PageKey => "logs";
    public override string NavLabel => "Logs";
    public override string NavHint => "Evidence & export";
    public override string NavWatermark => "LOGS";
    public override string NavGlyph => "\uE7C3";
    public override string NavDescription => "Launcher and mod logs";
    public override string Title => "Logs";
    public override string Subtitle => "Launcher diagnostics and a read-only tail of Sekiro Co-op's own log.";

    public IReadOnlyList<string> LevelOptions { get; }
    public ObservableCollection<LogEntry> Entries { get; } = new();

    [ObservableProperty] private string selectedLevel = "All";
    [ObservableProperty] private string searchText = string.Empty;
    [ObservableProperty] private bool autoRefresh;
    [ObservableProperty] private string appLogPath = string.Empty;
    [ObservableProperty] private string modLogPath = string.Empty;
    [ObservableProperty] private bool modLogExists;
    [ObservableProperty] private string modLogLastWrite = "never";
    [ObservableProperty] private string modLogTail = "Sekiro Co-op's log has not been created yet.";
    [ObservableProperty] private string sessionSummary = "No session snapshot yet.";
    [ObservableProperty] private string entryCountLabel = "0 entries";

    public string ModLogNote =>
        "Sekiro Co-op writes log.txt under %LOCALAPPDATA%\\sekiro-coop. The launcher only reads it; the " +
        "in-game overlay remains authoritative for session state.";

    public override async Task OnNavigatedToAsync()
    {
        await RunGuardedAsync(RefreshCoreAsync, "Logs", "Reading logs...");
        StartAutoRefresh();
    }

    public override Task OnNavigatedFromAsync()
    {
        StopAutoRefresh();
        return Task.CompletedTask;
    }

    private void OnLogEntryWritten(object? sender, LogEntry entry)
    {
        if (!AutoRefresh)
        {
            return;
        }

        _allEntries.Add(entry);
        if (_allEntries.Count > 2000)
        {
            _allEntries.RemoveRange(0, _allEntries.Count - 2000);
        }

        _dispatcher.InvokeAsync(() =>
        {
            if (Matches(entry))
            {
                Entries.Add(entry);
                TrimVisible();
                UpdateCount();
            }
        });
    }

    private async Task RefreshCoreAsync()
    {
        var snapshotEntries = _appLogger.Snapshot(2000);
        _allEntries.Clear();
        _allEntries.AddRange(snapshotEntries);
        _viewClearedAt = null;

        _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
        var game = await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
        var mod = await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
        var snapshot = await _sessionMonitor.GetSnapshotAsync(mod).ConfigureAwait(true);
        var tail = await ReadModLogTailAsync().ConfigureAwait(true);

        await _dispatcher.InvokeAsync(() =>
        {
            AppLogPath = _appLogger.CurrentLogFile;
            ModLogPath = snapshot.ModLogPath ?? _paths.ModLogFile;
            ModLogExists = snapshot.ModLogExists;
            ModLogLastWrite = snapshot.ModLogLastWriteUtc is { } written
                ? written.ToLocalTime().ToString("g")
                : "never";
            ModLogTail = string.IsNullOrWhiteSpace(tail) ? "The mod log is empty or does not exist yet." : tail;
            SessionSummary = snapshot.HasVerifiedConnection
                ? $"Mod log reports: {snapshot.LatestConnection?.Name} - {snapshot.LatestConnection?.Evidence}. " +
                  snapshot.VerificationNote
                : $"No connection is reported by the mod log. {snapshot.VerificationNote}";

            ApplyFilter();
        }).ConfigureAwait(true);
    }

    private LauncherSettings _settings = new();

    private void ApplyFilter()
    {
        Entries.Clear();
        foreach (var entry in _allEntries
                     .Where(e => _viewClearedAt is null || e.Timestamp > _viewClearedAt.Value)
                     .Where(Matches))
        {
            Entries.Add(entry);
        }

        TrimVisible();
        UpdateCount();
    }

    private bool Matches(LogEntry entry)
    {
        if (!string.Equals(SelectedLevel, "All", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(entry.LevelLabel, SelectedLevel, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var needle = SearchText.Trim();
        return entry.Message.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
               entry.Category.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
               (entry.Exception?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private void TrimVisible()
    {
        while (Entries.Count > 1500)
        {
            Entries.RemoveAt(0);
        }
    }

    private void UpdateCount()
    {
        EntryCountLabel = $"{Entries.Count}/{_allEntries.Count} entries";
    }

    partial void OnSelectedLevelChanged(string value) => ApplyFilter();
    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnAutoRefreshChanged(bool value)
    {
        if (value)
        {
            StartAutoRefresh();
        }
        else
        {
            StopAutoRefresh();
        }
    }

    private void StartAutoRefresh()
    {
        if (!AutoRefresh)
        {
            return;
        }

        _refreshCts ??= new CancellationTokenSource();
        var token = _refreshCts.Token;
        _ = LoopAsync(token);
    }

    private void StopAutoRefresh()
    {
        _refreshCts?.Cancel();
        _refreshCts?.Dispose();
        _refreshCts = null;
    }

    private async Task LoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(2.5), token).ConfigureAwait(false);
                await _dispatcher.InvokeAsync(() =>
                {
                    var snapshotEntries = _appLogger.Snapshot(2000);
                    _allEntries.Clear();
                    _allEntries.AddRange(snapshotEntries);
                    ApplyFilter();
                }).ConfigureAwait(false);
                await RefreshModTailOnlyAsync(token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Page left.
        }
        catch (Exception ex)
        {
            Logger.Warn("Logs", "Log auto-refresh failed.", ex);
        }
    }

    private async Task RefreshModTailOnlyAsync(CancellationToken token)
    {
        var tail = await ReadModLogTailAsync(token).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(tail))
        {
            return;
        }

        var path = _paths.ModLogFile;
        var exists = File.Exists(path);
        var lastWrite = exists
            ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero).ToLocalTime().ToString("g")
            : "never";
        await _dispatcher.InvokeAsync(() =>
        {
            ModLogPath = path;
            ModLogExists = exists;
            ModLogLastWrite = lastWrite;
            ModLogTail = tail;
        }).ConfigureAwait(false);
    }

    private static async Task<string> ReadModLogTailAsync(CancellationToken token = default)
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sekiro-coop", "log.txt");
        if (!File.Exists(path))
        {
            return string.Empty;
        }

        try
        {
            await using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var start = Math.Max(0, stream.Length - ModTailBytes);
            stream.Seek(start, SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var text = await reader.ReadToEndAsync(token).ConfigureAwait(false);
            if (start > 0)
            {
                var newline = text.IndexOf('\n');
                if (newline >= 0)
                {
                    text = text[(newline + 1)..];
                }
            }

            var lines = text.Replace("\r\n", "\n").Split('\n');
            return string.Join(Environment.NewLine, lines.TakeLast(220));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RunGuardedAsync(RefreshCoreAsync, "Logs", "Refreshing logs...");
    }

    [RelayCommand]
    private void OpenAppLogFolder()
    {
        Directory.CreateDirectory(_paths.LogDirectory);
        _shell.OpenFolder(_paths.LogDirectory);
    }

    [RelayCommand]
    private void OpenAppLog()
    {
        if (File.Exists(_appLogger.CurrentLogFile))
        {
            _shell.OpenFile(_appLogger.CurrentLogFile);
        }
        else
        {
            SetStatus("The launcher log file does not exist yet.", StatusTone.Warning);
        }
    }

    [RelayCommand]
    private void OpenModLog()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sekiro-coop", "log.txt");
        if (File.Exists(path))
        {
            _shell.OpenFile(path);
        }
        else
        {
            SetStatus("Sekiro Co-op's log does not exist yet. Launch the mod once.", StatusTone.Warning);
        }
    }

    [RelayCommand]
    private void ClearView()
    {
        _viewClearedAt = DateTimeOffset.Now;
        ApplyFilter();
        SetStatus("View cleared. Log files were not modified; only new entries will appear.", StatusTone.Success);
    }

    [RelayCommand]
    private void CopyVisible()
    {
        if (Entries.Count == 0)
        {
            SetStatus("There are no visible log entries to copy.", StatusTone.Warning);
            return;
        }

        var text = string.Join(Environment.NewLine, Entries.Select(e => e.FormatLine()));
        _clipboard.SetText(text);
        SetStatus($"{Entries.Count} visible log entr{(Entries.Count == 1 ? "y" : "ies")} copied.",
            StatusTone.Success);
    }

    [RelayCommand]
    private async Task ExportVisibleLogsAsync()
    {
        if (Entries.Count == 0)
        {
            SetStatus("There are no visible log entries to export.", StatusTone.Warning);
            return;
        }

        var path = _dialogs.PickSaveFile(
            "Export visible launcher log entries",
            "Log text (*.txt)|*.txt|All files (*.*)|*.*",
            $"sekiro-coop-hub-log-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var lines = new List<string>
        {
            "Sekiro Co-op Zero - visible launcher log entries",
            $"Exported: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}",
            $"Entries: {Entries.Count}",
            "Note: the original launcher log file was not deleted or modified.",
            string.Empty
        };
        lines.AddRange(Entries.Select(e => e.FormatLine()));

        await RunGuardedAsync(async () =>
        {
            await File.WriteAllTextAsync(path, string.Join(Environment.NewLine, lines), new UTF8Encoding(false))
                .ConfigureAwait(true);
            SetStatus($"Visible log entries exported to {path}.", StatusTone.Success);
        }, "Logs", "Exporting visible log entries...");
    }

    [RelayCommand]
    private void CopyDiagnostics()
    {
        var builder = new StringBuilder();
        builder.AppendLine("Sekiro Co-op Zero diagnostics");
        builder.AppendLine($"Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        builder.AppendLine($"Launcher log: {_appLogger.CurrentLogFile}");
        builder.AppendLine($"Mod log: {ModLogPath} (exists: {ModLogExists}, last write: {ModLogLastWrite})");
        builder.AppendLine($"Session: {SessionSummary}");
        builder.AppendLine();
        builder.AppendLine("Recent launcher entries:");
        foreach (var entry in _allEntries.TakeLast(400))
        {
            builder.AppendLine(entry.FormatLine());
        }

        builder.AppendLine();
        builder.AppendLine("Sekiro Co-op log tail:");
        builder.AppendLine(ModLogTail);
        _clipboard.SetText(builder.ToString());
        SetStatus("Diagnostics copied to the clipboard.", StatusTone.Success);
    }

    [RelayCommand]
    private async Task ExportDiagnosticsAsync()
    {
        var path = _dialogs.PickSaveFile(
            "Export diagnostics report",
            "Text report (*.txt)|*.txt",
            $"sekiro-coop-hub-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            CopyDiagnostics();
            var text = _clipboard.GetText() ?? string.Empty;
            await File.WriteAllTextAsync(path, text, new UTF8Encoding(false)).ConfigureAwait(true);
            SetStatus($"Diagnostics report written to {path}.", StatusTone.Success);
        }, "Logs", "Writing the diagnostics report...");
    }
}
