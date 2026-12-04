using System.Collections.ObjectModel;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.ViewModels;

public sealed partial class HostGameViewModel : PageViewModel
{
    private readonly IAppSettingsStore _settingsStore;
    private readonly IGameDetectionService _gameDetection;
    private readonly IModInstallationService _modInstallation;
    private readonly IModSettingsService _modSettings;
    private readonly IGameLaunchService _launchService;
    private readonly INetworkAdapterService _adapters;
    private readonly ISessionMonitor _sessionMonitor;
    private readonly IShellService _shell;
    private readonly IClipboardService _clipboard;
    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _dispatcher;
    private LauncherSettings _settings = new();
    private GameInstallation? _game;
    private ModInstallation? _mod;
    private CancellationTokenSource? _monitorCts;
    private SessionSnapshot? _lastSnapshot;
    private bool _loading;
    private bool _prepared;

    public HostGameViewModel(
        IAppSettingsStore settingsStore,
        IGameDetectionService gameDetection,
        IModInstallationService modInstallation,
        IModSettingsService modSettings,
        IGameLaunchService launchService,
        INetworkAdapterService adapters,
        ISessionMonitor sessionMonitor,
        IShellService shell,
        IClipboardService clipboard,
        INavigationService navigation,
        IUiDispatcher dispatcher,
        IAppLogger logger) : base(logger)
    {
        _settingsStore = settingsStore;
        _gameDetection = gameDetection;
        _modInstallation = modInstallation;
        _modSettings = modSettings;
        _launchService = launchService;
        _adapters = adapters;
        _sessionMonitor = sessionMonitor;
        _shell = shell;
        _clipboard = clipboard;
        _navigation = navigation;
        _dispatcher = dispatcher;

        TransportOptions = new ObservableCollection<TransportOption>();
        SelectedTransport = null;
        Slots = new ObservableCollection<PartySlotViewModel>(
            Enumerable.Range(0, AppConstants.LauncherVisibleSlots)
                .Select(i => new PartySlotViewModel(i == 0 ? "You (host)" : "Companion")));
        UpdateSlots(null);
    }

    public override string PageKey => "host";
    public override string NavLabel => "Host Game";
    public override string NavHint => "Open a world";
    public override string NavWatermark => "HOST";
    public override string NavGlyph => "\uE768";
    public override string NavDescription => "Open a co-op world";
    public override string Title => "Host Game";
    public override string Subtitle => "Prepare the host config, then launch through me3.";

    public ObservableCollection<TransportOption> TransportOptions { get; }
    public IReadOnlyList<int> PlayerCountOptions { get; } =
        Enumerable.Range(AppConstants.MinimumPlayers, AppConstants.MaximumPlayers - AppConstants.MinimumPlayers + 1)
            .ToArray();
    public ObservableCollection<NetworkAdapterInfo> Adapters { get; } = new();
    public ObservableCollection<PartySlotViewModel> Slots { get; }
    public ObservableCollection<string> Issues { get; } = new();

    [ObservableProperty] private string playerName = string.Empty;
    [ObservableProperty] private string password = string.Empty;
    [ObservableProperty] private TransportOption? selectedTransport;
    [ObservableProperty] private string portText = "28100";
    [ObservableProperty] private int maxPlayers = 4;
    [ObservableProperty] private NetworkAdapterInfo? selectedAdapter;
    [ObservableProperty] private string localJoinCode = string.Empty;
    [ObservableProperty] private string modJoinCode = string.Empty;
    [ObservableProperty] private string joinCodeNote = string.Empty;
    [ObservableProperty] private string gameStatus = "Not checked";
    [ObservableProperty] private string modStatus = "Not checked";
    [ObservableProperty] private StatusTone gameTone = StatusTone.Neutral;
    [ObservableProperty] private StatusTone modTone = StatusTone.Neutral;
    [ObservableProperty] private bool isGameRunning;
    [ObservableProperty] private bool connectionReported;
    [ObservableProperty] private string sessionEvent = "No connection reported by the mod log.";
    [ObservableProperty] private string sessionToneReason = "The launcher cannot query the mod directly.";
    [ObservableProperty] private string lastLaunchOutput = string.Empty;
    [ObservableProperty] private bool hasModJoinCode;

    public bool IsPrepared
    {
        get => _prepared;
        private set
        {
            if (SetProperty(ref _prepared, value))
            {
                OnPropertyChanged(nameof(PrepareLabel));
                UpdateSlots(_lastSnapshot);
            }
        }
    }

    public string PrepareLabel => IsPrepared ? "Host config saved" : "Save host setup";
    public string PlayerLimitNote =>
        $"Sekiro Co-op accepts {AppConstants.MinimumPlayers}-{AppConstants.MaximumPlayers} players; this limit is written to the mod INI. " +
        $"The launcher renders only {AppConstants.LauncherVisibleSlots} party slots and never verifies multi-player sync, " +
        "so the in-game overlay stays the only authority on who joined.";

    public bool IsAboveVisibleSlots => MaxPlayers > AppConstants.LauncherVisibleSlots;

    public string SlotCoverageNote =>
        $"{MaxPlayers} players selected, but only {AppConstants.LauncherVisibleSlots} slots are rendered. " +
        "The extra player(s) appear only in the mod's in-game overlay; the launcher cannot confirm them.";
    public string DiscoveryNote =>
        "Sekiro Co-op has no LAN discovery protocol. It uses Steam lobbies or a direct UDP address; " +
        "the launcher therefore never scans for hosts or invents a discovered server.";

    public override async Task OnNavigatedToAsync()
    {
        await RunGuardedAsync(LoadAsync, "Host", "Reading host configuration...");
        StartMonitor();
    }

    public override Task OnNavigatedFromAsync()
    {
        StopMonitor();
        return Task.CompletedTask;
    }

    private void RebuildTransportOptions(TransportMode preferred, GameInstallation game)
    {
        var options = new List<TransportOption>
        {
            new(TransportMode.Udp, "ZeroTier / LAN (UDP)",
                "The mod sends UDP over the ZeroTier virtual network. No router port forwarding is used.")
        };

        if (!game.IsCrackedInstall)
        {
            options.Add(new(TransportMode.Auto, "Automatic",
                "UDP first; the mod may try a Steam lobby after about 15 seconds."));
            options.Insert(1, new TransportOption(TransportMode.Steam, "Steam lobby",
                "Uses Sekiro's Steam ownership. Not available for cracked builds."));
        }

        TransportOptions.Clear();
        foreach (var option in options)
        {
            TransportOptions.Add(option);
        }

        SelectedTransport = TransportOptions.FirstOrDefault(t => t.Mode == preferred) ?? TransportOptions[0];
    }

    private async Task LoadAsync()
    {
        _loading = true;
        var settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
        _settings = settings;
        PlayerName = settings.PlayerName;
        Password = settings.Password;
        PortText = settings.UdpPort.ToString();
        MaxPlayers = Math.Clamp(settings.MaxPlayers, AppConstants.MinimumPlayers, AppConstants.MaximumPlayers);

        var game = await _gameDetection.DetectAsync(settings).ConfigureAwait(true);
        var mod = await _modInstallation.InspectAsync(settings.ModRootPath, game).ConfigureAwait(true);
        var adapters = await _adapters.GetAdaptersAsync().ConfigureAwait(true);
        _game = game;
        _mod = mod;

        RebuildTransportOptions(settings.DefaultTransport, game);

        await _dispatcher.InvokeAsync(() =>
        {
            GameStatus = game.StatusTitle;
            GameTone = game.Compatibility switch
            {
                GameCompatibility.Supported => StatusTone.Success,
                GameCompatibility.Unknown => StatusTone.Warning,
                GameCompatibility.Unsupported => StatusTone.Error,
                _ => StatusTone.Warning
            };
            ModStatus = mod.StatusTitle;
            ModTone = mod.Compatibility == ModCompatibility.Compatible ? StatusTone.Success : StatusTone.Warning;
            Issues.Clear();
            foreach (var issue in game.Issues.Select(i => $"{i.Severity}: {i.Message}")
                         .Concat(mod.Issues.Select(i => $"{i.Severity}: {i.Message}")))
            {
                Issues.Add(issue);
            }

            Adapters.Clear();
            foreach (var adapter in adapters)
            {
                Adapters.Add(adapter);
            }

            SelectedAdapter = _adapters.PickPreferred(adapters, settings.PreferredAdapterId, settings.PreferZeroTier);
            _loading = false;
            UpdateJoinCode();
        }).ConfigureAwait(true);
    }

    partial void OnSelectedAdapterChanged(NetworkAdapterInfo? value)
    {
        if (!_loading)
        {
            UpdateJoinCode();
        }
    }

    partial void OnSelectedTransportChanged(TransportOption? value)
    {
        if (!_loading)
        {
            IsPrepared = false;
            UpdateJoinCode();
        }
    }

    partial void OnPortTextChanged(string value)
    {
        if (!_loading)
        {
            IsPrepared = false;
            UpdateJoinCode();
        }
    }

    partial void OnPasswordChanged(string value) => IsPrepared = false;
    partial void OnPlayerNameChanged(string value) => IsPrepared = false;

    partial void OnMaxPlayersChanged(int value)
    {
        IsPrepared = false;
        OnPropertyChanged(nameof(IsAboveVisibleSlots));
        OnPropertyChanged(nameof(SlotCoverageNote));
    }

    private void UpdateJoinCode()
    {
        if (SelectedTransport is null || SelectedTransport.Mode == TransportMode.Steam)
        {
            LocalJoinCode = string.Empty;
            JoinCodeNote = "Steam lobbies do not use an IP join code. Everyone needs the same password and a Steam copy of Sekiro.";
            return;
        }

        if (!int.TryParse(PortText, out var port) || port is < 1024 or > 65535)
        {
            LocalJoinCode = string.Empty;
            JoinCodeNote = "Enter a UDP port between 1024 and 65535.";
            return;
        }

        var address = SelectedAdapter?.PrimaryIPv4;
        if (string.IsNullOrWhiteSpace(address) || !IPAddress.TryParse(address, out var ip))
        {
            LocalJoinCode = string.Empty;
            JoinCodeNote = "Select a network adapter with an IPv4 address. ZeroTier adapters are listed with a badge.";
            return;
        }

        LocalJoinCode = EndpointParser.Format(ip, port);
        if (SelectedAdapter!.IsZeroTier)
        {
            JoinCodeNote =
                "Share this ZeroTier address with players on the same ZeroTier network. " +
                "The host must have joined that network already; no port forwarding is needed.";
        }
        else if (_settings.PreferZeroTier)
        {
            JoinCodeNote =
                "ZeroTier is enabled but this adapter is not ZeroTier. Connect ZeroTier One to your network " +
                "and refresh, or turn off 'Prefer a ZeroTier adapter' in Network Settings.";
        }
        else
        {
            JoinCodeNote =
                "Share this LAN address with players on the same local network. " +
                "Internet players need port forwarding or the mod's UPnP join code.";
        }
    }

    private bool TryBuildHostSettings(out string? error)
    {
        error = null;
        if (!int.TryParse(PortText, out var port) || port is < 1024 or > 65535)
        {
            error = "Enter a UDP port between 1024 and 65535.";
            return false;
        }

        if (MaxPlayers is < AppConstants.MinimumPlayers or > AppConstants.MaximumPlayers)
        {
            error =
                $"Sekiro Co-op supports between {AppConstants.MinimumPlayers} and {AppConstants.MaximumPlayers} players.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            error = "Sekiro Co-op keeps co-op disabled while the password is empty. Enter the shared password.";
            return false;
        }

        if (SelectedTransport is null)
        {
            error = "Choose a transport.";
            return false;
        }

        if (SelectedTransport.Mode is TransportMode.Udp or TransportMode.Auto &&
            (SelectedAdapter is null || string.IsNullOrWhiteSpace(SelectedAdapter.PrimaryIPv4)))
        {
            error = "Select a network adapter with an IPv4 address for direct UDP.";
            return false;
        }

        if (SelectedTransport.Mode is TransportMode.Udp or TransportMode.Auto && _settings.PreferZeroTier)
        {
            if (!Adapters.Any(a => a.IsZeroTier && a.HasUsableIpv4))
            {
                error =
                    "ZeroTier is enabled but no ZeroTier adapter is connected. Start ZeroTier One, join your " +
                    "network, then refresh. You can turn ZeroTier off in Network Settings.";
                return false;
            }

            if (SelectedAdapter is null || !SelectedAdapter.IsZeroTier)
            {
                error = "Select the ZeroTier adapter; it is the adapter other players can reach without port forwarding.";
                return false;
            }
        }

        _settings.PlayerName = PlayerName.Trim();
        _settings.Password = Password;
        _settings.DefaultTransport = SelectedTransport.Mode;
        _settings.UdpPort = port;
        _settings.MaxPlayers = MaxPlayers;
        _settings.PreferredAdapterId = SelectedAdapter?.Id;
        return true;
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RunGuardedAsync(LoadAsync, "Host", "Refreshing environment...");
        StartMonitor();
    }

    [RelayCommand]
    private async Task PrepareHostAsync()
    {
        await RunGuardedAsync(async () =>
        {
            if (!await PrepareCoreAsync().ConfigureAwait(true))
            {
                return;
            }
        }, "Host", "Writing the host configuration...");
    }

    [RelayCommand]
    private async Task LaunchHostAsync()
    {
        await RunGuardedAsync(async () =>
        {
            if (!IsPrepared && !await PrepareCoreAsync().ConfigureAwait(true))
            {
                return;
            }

            var game = _game ?? await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
            var mod = _mod ?? await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
            var result = await _launchService.LaunchAsync(mod, game, _settings).ConfigureAwait(true);
            LastLaunchOutput = string.Join(Environment.NewLine,
                new[] { result.StandardOutput, result.StandardError }.Where(s => !string.IsNullOrWhiteSpace(s)));

            SetStatus(result.Message, result.Status switch
            {
                LaunchStatus.GameProcessDetected => StatusTone.Success,
                LaunchStatus.CommandAccepted => StatusTone.Warning,
                LaunchStatus.Refused => StatusTone.Warning,
                _ => StatusTone.Error
            });

            if (result.Succeeded)
            {
                StartMonitor();
                await Task.Delay(1500).ConfigureAwait(true);
                await PollOnceAsync().ConfigureAwait(true);
            }
        }, "Host", "Launching Sekiro through me3...");
    }

    private async Task<bool> PrepareCoreAsync()
    {
        if (!TryBuildHostSettings(out var validationError))
        {
            SetStatus(validationError!, StatusTone.Error);
            return false;
        }

        var game = await _gameDetection.DetectAsync(_settings).ConfigureAwait(true);
        var mod = await _modInstallation.InspectAsync(_settings.ModRootPath, game).ConfigureAwait(true);
        _game = game;
        _mod = mod;

        // Allow cracked installations: the build cannot be catalog-verified, but
        // Sekiro Co-op can still be loaded through direct DLL injection.
        if (game.Compatibility == GameCompatibility.Unsupported)
        {
            SetStatus(
                "The installed game build was verified as unsupported by Sekiro Co-op. " + game.StatusDetail,
                StatusTone.Error);
            return false;
        }

        if (game.Compatibility == GameCompatibility.NotFound ||
            game.InstallationStatus != GameInstallationStatus.ReadyToLaunch)
        {
            SetStatus("Game executable not found. Choose the game folder in Game Settings.", StatusTone.Error);
            return false;
        }

        if (mod.Compatibility != ModCompatibility.Compatible)
        {
            SetStatus("Sekiro Co-op is not ready. Install it in Mod Manager first.", StatusTone.Error);
            return false;
        }

        _settings.LastRole = "Host";
        _settings.Password = Password;
        await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
        var write = await _modSettings.WriteHostAsync(mod, _settings, game.IsCrackedInstall).ConfigureAwait(true);
        if (!write.Success)
        {
            SetStatus(write.Error ?? "The host settings could not be written.", StatusTone.Error);
            return false;
        }

        var profile = await _modInstallation.EnsureLauncherProfileAsync(mod).ConfigureAwait(true);
        IsPrepared = true;
        UpdateJoinCode();
        Logger.Info("Host", $"Prepared host configuration with keys: {string.Join(", ", write.WrittenKeys)}.");
        SetStatus(
            "Host settings written. Launch, then use the Kindred Bell in-game to open your world; " +
            $"the launcher does not confirm the session. me3 profile: {Path.GetFileName(profile)}.",
            StatusTone.Success);
        return true;
    }

    [RelayCommand]
    private void CopyLocalJoinCode()
    {
        if (!string.IsNullOrWhiteSpace(LocalJoinCode))
        {
            _clipboard.SetText(LocalJoinCode);
            SetStatus("Local join code copied.", StatusTone.Success);
        }
    }

    [RelayCommand]
    private void CopyModJoinCode()
    {
        if (!string.IsNullOrWhiteSpace(ModJoinCode))
        {
            _clipboard.SetText(ModJoinCode);
            SetStatus("Mod-written join code copied.", StatusTone.Success);
        }
    }

    [RelayCommand]
    private void OpenModFolder()
    {
        var path = _mod?.RootPath ?? _settings.ModRootPath;
        if (!string.IsNullOrWhiteSpace(path))
        {
            _shell.OpenFolder(path);
        }
    }

    [RelayCommand]
    private void OpenNetworkSettings() => _navigation.Navigate("network");

    [RelayCommand]
    private void OpenModManager() => _navigation.Navigate("mods");

    [RelayCommand]
    private void OpenModLog()
    {
        if (File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "sekiro-coop", "log.txt")))
        {
            _shell.OpenFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "sekiro-coop", "log.txt"));
        }
        else
        {
            SetStatus("The Sekiro Co-op log does not exist yet. Launch the mod once.", StatusTone.Warning);
        }
    }

    private void StartMonitor()
    {
        _monitorCts ??= new CancellationTokenSource();
        _ = MonitorLoopAsync(_monitorCts.Token);
    }

    private void StopMonitor()
    {
        _monitorCts?.Cancel();
        _monitorCts?.Dispose();
        _monitorCts = null;
    }

    private async Task MonitorLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), token).ConfigureAwait(false);
                await PollOnceAsync(token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Page left.
        }
        catch (Exception ex)
        {
            Logger.Warn("Host", "Host session monitor failed.", ex);
        }
    }

    private async Task PollOnceAsync(CancellationToken token = default)
    {
        var game = _game ?? await _gameDetection.DetectAsync(_settings, token).ConfigureAwait(false);
        var mod = _mod ?? await _modInstallation.InspectAsync(_settings.ModRootPath, game, token).ConfigureAwait(false);
        var snapshot = await _sessionMonitor.GetSnapshotAsync(mod, token).ConfigureAwait(false);
        await _dispatcher.InvokeAsync(() => ApplySnapshot(snapshot)).ConfigureAwait(false);
    }

    private void ApplySnapshot(SessionSnapshot snapshot)
    {
        IsGameRunning = snapshot.GameProcessRunning;
        HasModJoinCode = snapshot.JoinCode.Exists;
        ModJoinCode = snapshot.JoinCode.Raw;
        ConnectionReported = snapshot.HasVerifiedConnection;
        SessionEvent = snapshot.LatestConnection is { } connection
            ? $"{connection.Name} - {connection.Evidence}"
            : snapshot.LastLogLine ?? "No connection reported by the mod log.";
        SessionToneReason = snapshot.VerificationNote;
        _lastSnapshot = snapshot;
        UpdateSlots(snapshot);
    }

    private void UpdateSlots(SessionSnapshot? snapshot)
    {
        var selfName = string.IsNullOrWhiteSpace(PlayerName) ? "You" : PlayerName.Trim();
        var peerEvidence = snapshot?.HasVerifiedConnection == true;
        var localRole = snapshot?.LocalRole ?? "Unknown";
        Slots[0].SetRole(localRole == "Joiner" ? "You (joiner)" : "You (host)");
        var peerRole = localRole == "Joiner" ? "Host" : "Joiner";
        var selfState = PartySlotStates.ForLocal(IsPrepared, IsGameRunning, peerEvidence);
        Slots[0].Set(
            selfName,
            peerEvidence
                ? "Host session reported by the mod log"
                : IsGameRunning
                    ? "Host game running; session unverified"
                    : IsPrepared
                        ? "Host configuration ready"
                        : "Not prepared",
            IsPrepared
                ? "Use the Kindred Bell in-game; the overlay is authoritative"
                : "Launcher configuration only",
            true,
            true,
            selfState);

        var departureShown = false;
        for (var i = 1; i < Slots.Count; i++)
        {
            var peer = snapshot?.Peers.ElementAtOrDefault(i - 1);
            if (peer is not null)
            {
                Slots[i].SetRole(peerRole);
                Slots[i].Set(
                    peer.Name,
                    "Connection reported by mod log",
                    peer.SeenUtc is { } seen ? $"Seen {seen.ToLocalTime():HH:mm:ss}" : peer.Evidence,
                    true,
                    false,
                    PartySlotState.Connected,
                    peer.PingMs is { } ping ? $"RTT {ping} ms" : string.Empty);
            }
            else if (snapshot?.PeerDepartureReported == true && !departureShown)
            {
                departureShown = true;
                Slots[i].Set(
                    "Companion",
                    "Disconnected (name not logged)",
                    "The mod log reports a peer left; it does not always name the peer.",
                    false,
                    false,
                    PartySlotState.Disconnected);
            }
            else
            {
                Slots[i].Set("Empty slot", "No connection reported",
                    "Sekiro Co-op log / in-game overlay", false, false, PartySlotState.Empty);
            }
        }
    }
}
