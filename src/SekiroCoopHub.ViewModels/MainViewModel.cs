using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

public sealed partial class MainViewModel : ViewModelBase
{
    private readonly NavigationService _navigation;
    private readonly IAppSettingsStore _settingsStore;
    private readonly IGameDetectionService _gameDetection;
    private readonly IModInstallationService _modInstallation;
    private readonly IGameLaunchService _launchService;
    private readonly ISessionMonitor _sessionMonitor;
    private readonly IZeroTierPresenceService _presence;
    private readonly INetworkAdapterService _adapters;
    private readonly IUiDispatcher _dispatcher;
    private readonly CancellationTokenSource _monitorCts = new();
    private readonly SemaphoreSlim _navigationGate = new(1, 1);
    private PageViewModel? _activePage;
    private Task? _monitorTask;
    private Task? _presenceTask;
    private GameInstallation? _lastGame;
    private ModInstallation? _lastMod;
    private IReadOnlyList<NetworkAdapterInfo> _lastAdapters = Array.Empty<NetworkAdapterInfo>();
    private DateTimeOffset _lastAdapterReadUtc = DateTimeOffset.MinValue;

    public MainViewModel(
        IEnumerable<PageViewModel> pages,
        NavigationService navigation,
        IAppSettingsStore settingsStore,
        IGameDetectionService gameDetection,
        IModInstallationService modInstallation,
        IGameLaunchService launchService,
        ISessionMonitor sessionMonitor,
        IZeroTierPresenceService presence,
        INetworkAdapterService adapters,
        IUiDispatcher dispatcher,
        IAppLogger logger) : base(logger)
    {
        _navigation = navigation;
        _settingsStore = settingsStore;
        _gameDetection = gameDetection;
        _modInstallation = modInstallation;
        _launchService = launchService;
        _sessionMonitor = sessionMonitor;
        _presence = presence;
        _adapters = adapters;
        _dispatcher = dispatcher;

        foreach (var page in pages)
        {
            navigation.Register(page);
            NavItems.Add(new NavItemViewModel(page));
        }

        navigation.Navigated += OnNavigated;
    }

    public ObservableCollection<NavItemViewModel> NavItems { get; } = new();

    [ObservableProperty]
    private PageViewModel? currentPage;

    [ObservableProperty]
    private bool isCompact;

    [ObservableProperty]
    private string gameChip = "Game: checking";
    [ObservableProperty]
    private string modChip = "Mod: checking";
    [ObservableProperty]
    private string me3Chip = "me3: checking";
    [ObservableProperty]
    private string steamChip = "Steam: checking";

    [ObservableProperty]
    private bool gameOk;
    [ObservableProperty]
    private bool modOk;
    [ObservableProperty]
    private bool me3Ok;
    [ObservableProperty]
    private bool steamOk;

    public string VersionLabel =>
        typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    private void OnNavigated(object? sender, PageViewModel page)
    {
        _ = HandleNavigationAsync(page);
    }

    private async Task HandleNavigationAsync(PageViewModel page)
    {
        await _navigationGate.WaitAsync();
        try
        {
            if (ReferenceEquals(_activePage, page) && CurrentPage is not null)
            {
                return;
            }

            if (_activePage is not null)
            {
                _activePage.IsActive = false;
                try
                {
                    await _activePage.OnNavigatedFromAsync().ConfigureAwait(true);
                }
                catch (Exception ex)
                {
                    Logger.Warn("Navigation", $"OnNavigatedFrom failed for {_activePage.PageKey}.", ex);
                }
            }

            _activePage = page;
            page.IsActive = true;
            await _dispatcher.InvokeAsync(() =>
            {
                CurrentPage = page;
                foreach (var item in NavItems)
                {
                    item.IsSelected = string.Equals(item.Key, page.PageKey, StringComparison.OrdinalIgnoreCase);
                }
            }).ConfigureAwait(true);

            try
            {
                await page.OnNavigatedToAsync().ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                Logger.Error("Navigation", $"OnNavigatedTo failed for {page.PageKey}.", ex);
                page.SetStatus(ex.Message, StatusTone.Error);
            }
        }
        finally
        {
            _navigationGate.Release();
        }
    }

    [RelayCommand]
    private void Navigate(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            _navigation.Navigate(key);
        }
    }

    [RelayCommand]
    private async Task RefreshEnvironmentAsync()
    {
        try
        {
            var settings = await _settingsStore.LoadAsync(_monitorCts.Token).ConfigureAwait(true);
            var game = await _gameDetection.DetectAsync(settings, _monitorCts.Token).ConfigureAwait(true);
            var mod = await _modInstallation.InspectAsync(settings.ModRootPath, game).ConfigureAwait(true);
            var me3 = _launchService.ResolveMe3(settings.Me3Path);
            _lastGame = game;
            _lastMod = mod;

            await _dispatcher.InvokeAsync(() =>
            {
                GameOk = game.Compatibility == GameCompatibility.Supported;
                GameChip = game.Compatibility switch
                {
                    GameCompatibility.Supported => "Game build verified",
                    GameCompatibility.Unknown => "Sekiro build unknown",
                    GameCompatibility.Unsupported => "Sekiro unsupported",
                    _ => "Sekiro not found"
                };
                ModOk = mod.Compatibility == ModCompatibility.Compatible;
                ModChip = mod.Compatibility switch
                {
                    ModCompatibility.Compatible => $"Co-op {mod.DisplayVersion}",
                    ModCompatibility.Unverified => "Mod unverified",
                    _ => "Mod not configured"
                };
                Me3Ok = me3.IsTrusted;
                Me3Chip = me3.IsTrusted
                    ? "me3 ready"
                    : me3.RequiresConfirmation ? "me3 unverified" : "me3 missing";
                SteamOk = game.IsCrackedInstall || game.SteamRunning;
                SteamChip = game.IsCrackedInstall ? "Not required (cracked)" : (game.SteamRunning ? "Steam running" : "Steam closed");
            }).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            Logger.Warn("Environment", "Background environment refresh failed.", ex);
        }
    }

    public async Task StartMonitoringAsync()
    {
        if (_monitorTask is not null)
        {
            return;
        }

        _navigation.Navigate("home");
        await RefreshEnvironmentAsync().ConfigureAwait(true);
        _monitorTask = MonitorLoopAsync();
        _presenceTask = PresenceLoopAsync();
    }

    /// <summary>
    /// Keeps this launcher's presence announcement current even while the user is
    /// not on Home. The presence service itself announces every few seconds; this
    /// loop only updates what is announced (role, address, running game).
    /// </summary>
    private async Task PresenceLoopAsync()
    {
        try
        {
            while (!_monitorCts.IsCancellationRequested)
            {
                try
                {
                    await UpdatePresenceAsync(_monitorCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Debug("Presence", $"Presence self-update failed: {ex.Message}");
                }

                await Task.Delay(TimeSpan.FromSeconds(6), _monitorCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    private async Task UpdatePresenceAsync(CancellationToken token)
    {
        var settings = await _settingsStore.LoadAsync(token).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(settings.PeerId))
        {
            settings.PeerId = Guid.NewGuid().ToString("N");
            await _settingsStore.SaveAsync(settings).ConfigureAwait(false);
        }

        var now = DateTimeOffset.UtcNow;
        if (now - _lastAdapterReadUtc > TimeSpan.FromSeconds(20))
        {
            _lastAdapters = await _adapters.GetAdaptersAsync(token).ConfigureAwait(false);
            _lastAdapterReadUtc = now;
        }

        var zeroTier = _lastAdapters
            .Where(a => a.IsZeroTier && a.HasUsableIpv4)
            .OrderByDescending(a => a.ZeroTierConfidence)
            .FirstOrDefault();
        var address = zeroTier?.PrimaryIPv4
                      ?? _adapters.PickPreferred(_lastAdapters, settings.PreferredAdapterId, settings.PreferZeroTier)?.PrimaryIPv4;

        SessionSnapshot snapshot;
        if (_lastMod is { } mod)
        {
            snapshot = await _sessionMonitor.GetSnapshotAsync(mod, token).ConfigureAwait(false);
        }
        else
        {
            snapshot = new SessionSnapshot();
        }

        var role = snapshot.LocalRole switch
        {
            "Host" => PresenceRole.Host,
            "Joiner" => PresenceRole.Joiner,
            _ => PresenceRole.Idle
        };

        if (role == PresenceRole.Idle && snapshot.GameProcessRunning)
        {
            role = settings.LastRole switch
            {
                "Host" => PresenceRole.Host,
                "Joiner" => PresenceRole.Joiner,
                _ => PresenceRole.Idle
            };
        }

        if (role == PresenceRole.Host && string.IsNullOrWhiteSpace(settings.Password))
        {
            role = PresenceRole.Idle;
        }

        var self = new PresenceSelfState
        {
            PeerId = settings.PeerId,
            PlayerName = string.IsNullOrWhiteSpace(settings.PlayerName) ? "Traveler" : settings.PlayerName.Trim(),
            Role = role,
            HostAddress = role == PresenceRole.Host ? address : null,
            HostPort = settings.UdpPort,
            MaxPlayers = settings.MaxPlayers,
            PasswordRequired = !string.IsNullOrWhiteSpace(settings.Password),
            InGame = snapshot.GameProcessRunning,
            LauncherVersion = VersionLabel,
            GameBuild = _lastGame?.ExecutableSizeBytes is { } size
                ? size == AppConstants.SupportedSekiroExeSize ? "1.06" : size.ToString()
                : "unknown"
        };

        if (_presence.IsRunning)
        {
            _presence.UpdateSelf(self);
        }
        else
        {
            await _presence.StartAsync(self, token).ConfigureAwait(false);
            Logger.Info("Presence", "Launcher presence started for the ZeroTier network.");
        }
    }

    private async Task MonitorLoopAsync()
    {
        try
        {
            while (!_monitorCts.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(12), _monitorCts.Token).ConfigureAwait(false);
                await RefreshEnvironmentAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    public void UpdateWindowWidth(double width)
    {
        var compact = width < 1200;
        if (IsCompact != compact)
        {
            _dispatcher.InvokeAsync(() => IsCompact = compact);
        }
    }

    public void Shutdown()
    {
        _monitorCts.Cancel();
        if (_presence is IDisposable disposable)
        {
            disposable.Dispose();
        }

        _monitorCts.Dispose();
    }
}
