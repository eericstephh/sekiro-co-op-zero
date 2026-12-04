using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.ViewModels;

public sealed partial class JoinGameViewModel : PageViewModel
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

    public JoinGameViewModel(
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
                .Select(i => new PartySlotViewModel(i == 0 ? "You (joiner)" : "Companion")));
        UpdateSlots(null);
    }

    public override string PageKey => "join";
    public override string NavLabel => "Join Game";
    public override string NavHint => "Enter a world";
    public override string NavWatermark => "JOIN";
    public override string NavGlyph => "\uE71B";
    public override string NavDescription => "Connect to a host";
    public override string Title => "Join Game";
    public override string Subtitle => "Write the joiner configuration, then launch and use the Kindred Charm.";

    public ObservableCollection<TransportOption> TransportOptions { get; }
    public ObservableCollection<string> RecentHosts { get; } = new();
    public ObservableCollection<string> Issues { get; } = new();
    public ObservableCollection<PartySlotViewModel> Slots { get; }

    [ObservableProperty] private string playerName = string.Empty;
    [ObservableProperty] private string password = string.Empty;
    [ObservableProperty] private TransportOption? selectedTransport;
    [ObservableProperty] private string hostAddress = string.Empty;
    [ObservableProperty] private string portText = "28100";
    [ObservableProperty] private string normalizedEndpoint = string.Empty;
    [ObservableProperty] private string endpointHint = "Enter the host's IP address, for example 192.168.1.20:28100.";
    [ObservableProperty] private string gameStatus = "Not checked";
    [ObservableProperty] private string modStatus = "Not checked";
    [ObservableProperty] private StatusTone gameTone = StatusTone.Neutral;
    [ObservableProperty] private StatusTone modTone = StatusTone.Neutral;
    [ObservableProperty] private bool isGameRunning;
    [ObservableProperty] private bool connectionReported;
    [ObservableProperty] private string sessionEvent = "No connection reported by the mod log.";
    [ObservableProperty] private string lastLaunchOutput = string.Empty;
    [ObservableProperty] private bool isDirectTransport;
    [ObservableProperty] private string zeroTierStatus = "ZeroTier not detected.";
    [ObservableProperty] private bool zeroTierReady;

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

    public string PrepareLabel => IsPrepared ? "Join config saved" : "Save join setup";

    public string PartyNote =>
        $"The launcher renders {AppConstants.LauncherVisibleSlots} slots, while Sekiro Co-op can accept up to {AppConstants.MaximumPlayers}. " +
        "Joining never writes max_players: the host owns the limit, and only the in-game overlay shows the real party.";

    public string SteamNote =>
        "Steam lobbies form only when both players own Sekiro on Steam. The launcher cannot create a lobby; " +
        "the mod does that and the in-game overlay confirms the result.";

    public string JoinCodeNote =>
        "Use the host's ZeroTier address and port. Both PCs must be joined to the same ZeroTier network; " +
        "no router port forwarding is involved. The mod's udp_join_code.txt (UPnP) is only relevant when " +
        "ZeroTier is turned off and the host exposes a public UDP port.";

    public override async Task OnNavigatedToAsync()
    {
        await RunGuardedAsync(LoadAsync, "Join", "Reading join configuration...");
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
                "Connect to the host's ZeroTier address. No router port forwarding is used.")
        };

        if (!game.IsCrackedInstall)
        {
            options.Add(new TransportOption(TransportMode.Steam, "Steam lobby",
                "Use Sekiro's Steam online code. Both players need the Steam version and the same password."));
            options.Add(new TransportOption(TransportMode.Auto, "Automatic",
                "Try the UDP address first; the mod may search Steam if the direct connection does not answer."));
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
        HostAddress = settings.LastHostAddress;
        PortText = settings.UdpPort.ToString();

        var game = await _gameDetection.DetectAsync(settings).ConfigureAwait(true);
        var mod = await _modInstallation.InspectAsync(settings.ModRootPath, game).ConfigureAwait(true);
        var adapters = await _adapters.GetAdaptersAsync().ConfigureAwait(true);
        _game = game;
        _mod = mod;

        RebuildTransportOptions(settings.DefaultTransport, game);

        var zeroTier = adapters
            .Where(a => a.IsZeroTier && a.HasUsableIpv4)
            .OrderByDescending(a => a.ZeroTierConfidence)
            .FirstOrDefault();
        ZeroTierReady = zeroTier is not null;
        ZeroTierStatus = zeroTier is not null
            ? $"ZeroTier connected: {zeroTier.DisplayName} - {zeroTier.PrimaryIPv4}. Use the host's ZeroTier address."
            : "ZeroTier is not connected. Start ZeroTier One and join the same network as the host.";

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

            RecentHosts.Clear();
            foreach (var host in settings.RecentHosts)
            {
                RecentHosts.Add(host);
            }

            _loading = false;
            UpdateEndpoint();
        }).ConfigureAwait(true);
    }

    partial void OnSelectedTransportChanged(TransportOption? value)
    {
        if (_loading)
        {
            return;
        }

        IsPrepared = false;
        IsDirectTransport = value?.Mode is not TransportMode.Steam;
        UpdateEndpoint();
    }

    partial void OnHostAddressChanged(string value)
    {
        if (!_loading)
        {
            IsPrepared = false;
            UpdateEndpoint();
        }
    }

    partial void OnPortTextChanged(string value)
    {
        if (!_loading)
        {
            IsPrepared = false;
            UpdateEndpoint();
        }
    }

    partial void OnPasswordChanged(string value) => IsPrepared = false;
    partial void OnPlayerNameChanged(string value) => IsPrepared = false;

    private void UpdateEndpoint()
    {
        IsDirectTransport = SelectedTransport?.Mode is not TransportMode.Steam;
        if (!IsDirectTransport)
        {
            NormalizedEndpoint = string.Empty;
            EndpointHint = "No IP address is needed for a Steam lobby.";
            return;
        }

        if (string.IsNullOrWhiteSpace(HostAddress))
        {
            NormalizedEndpoint = string.Empty;
            EndpointHint = "Enter the host's IP address. Host names are not accepted by the mod.";
            return;
        }

        var port = int.TryParse(PortText, out var parsedPort) ? parsedPort : LauncherSettings.DefaultUdpPort;
        var validation = EndpointParser.Parse(HostAddress, port);
        if (validation.IsValid && validation.Endpoint is not null)
        {
            NormalizedEndpoint = validation.Normalized;
            EndpointHint = "The mod will use this literal address in udp_host_address.";
        }
        else
        {
            NormalizedEndpoint = string.Empty;
            EndpointHint = validation.Error ?? "The address is not valid.";
        }
    }

    [RelayCommand]
    private void UseRecentHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return;
        }

        var parsed = EndpointParser.Parse(host, LauncherSettings.DefaultUdpPort);
        if (parsed.IsValid && parsed.Endpoint is not null)
        {
            HostAddress = parsed.Endpoint.Address.ToString();
            PortText = parsed.Endpoint.Port.ToString();
        }
        else
        {
            HostAddress = host;
        }

        IsPrepared = false;
    }

    [RelayCommand]
    private void PasteFromClipboard()
    {
        try
        {
            var text = _clipboard.GetText()?.Trim();
            if (!string.IsNullOrWhiteSpace(text))
            {
                HostAddress = text;
                SetStatus("Pasted join code from the clipboard.", StatusTone.Neutral);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Could not read the clipboard: {ex.Message}", StatusTone.Warning);
        }
    }

    [RelayCommand]
    private void CopyEndpoint()
    {
        if (string.IsNullOrWhiteSpace(NormalizedEndpoint))
        {
            return;
        }

        _clipboard.SetText(NormalizedEndpoint);
        SetStatus("Endpoint copied.", StatusTone.Success);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RunGuardedAsync(LoadAsync, "Join", "Refreshing environment...");
        StartMonitor();
    }

    [RelayCommand]
    private async Task PrepareJoinAsync()
    {
        await RunGuardedAsync(async () =>
        {
            await PrepareCoreAsync().ConfigureAwait(true);
        }, "Join", "Writing the join configuration...");
    }

    [RelayCommand]
    private async Task LaunchJoinAsync()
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
        }, "Join", "Launching Sekiro through me3...");
    }

    private async Task<bool> PrepareCoreAsync()
    {
        if (SelectedTransport is null)
        {
            SetStatus("Choose a transport.", StatusTone.Error);
            return false;
        }

        if (!int.TryParse(PortText, out var port) || port is < 1024 or > 65535)
        {
            SetStatus("Enter a UDP port between 1024 and 65535.", StatusTone.Error);
            return false;
        }

        if (string.IsNullOrWhiteSpace(Password))
        {
            SetStatus("Sekiro Co-op keeps co-op disabled while the password is empty. Enter the host's password.",
                StatusTone.Error);
            return false;
        }

        if (_settings.PreferZeroTier && SelectedTransport.Mode is TransportMode.Udp or TransportMode.Auto && !ZeroTierReady)
        {
            SetStatus(
                "ZeroTier is enabled but this PC is not connected to a ZeroTier network. Start ZeroTier One, " +
                "join the host's network, then refresh. ZeroTier can be turned off in Network Settings.",
                StatusTone.Error);
            return false;
        }

        if (SelectedTransport.Mode is TransportMode.Udp or TransportMode.Auto)
        {
            var validation = EndpointParser.Parse(HostAddress, port);
            if (!validation.IsValid || validation.Endpoint is null)
            {
                SetStatus(validation.Error ?? "Enter a valid host IP address.", StatusTone.Error);
                return false;
            }

            port = validation.Endpoint.Port;
            HostAddress = validation.Endpoint.Address.ToString();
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

        _settings.PlayerName = PlayerName.Trim();
        _settings.Password = Password;
        _settings.DefaultTransport = SelectedTransport.Mode;
        _settings.UdpPort = port;
        _settings.LastHostAddress = SelectedTransport.Mode == TransportMode.Steam
            ? string.Empty
            : HostAddress.Trim();
        _settings.LastRole = "Joiner";
        if (!string.IsNullOrWhiteSpace(_settings.LastHostAddress))
        {
            _settings.AddRecentHost(_settings.LastHostAddress);
        }

        await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
        var write = await _modSettings.WriteJoinAsync(mod, _settings, game.IsCrackedInstall).ConfigureAwait(true);
        if (!write.Success)
        {
            SetStatus(write.Error ?? "The join settings could not be written.", StatusTone.Error);
            return false;
        }

        await _modInstallation.EnsureLauncherProfileAsync(mod).ConfigureAwait(true);
        IsPrepared = true;

        RecentHosts.Clear();
        foreach (var host in _settings.RecentHosts)
        {
            RecentHosts.Add(host);
        }

        Logger.Info("Join", $"Prepared join configuration with keys: {string.Join(", ", write.WrittenKeys)}.");
        SetStatus(
            "Join settings written. Launch the game, rest at the Dilapidated Temple idol, and use the Kindred Charm. " +
            "The launcher cannot confirm the connection; the in-game overlay is authoritative.",
            StatusTone.Success);
        return true;
    }

    [RelayCommand]
    private void OpenNetworkSettings() => _navigation.Navigate("network");

    [RelayCommand]
    private void OpenModManager() => _navigation.Navigate("mods");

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
            Logger.Warn("Join", "Join session monitor failed.", ex);
        }
    }

    private async Task PollOnceAsync(CancellationToken token = default)
    {
        var game = _game ?? await _gameDetection.DetectAsync(_settings, token).ConfigureAwait(false);
        var mod = _mod ?? await _modInstallation.InspectAsync(_settings.ModRootPath, game, token).ConfigureAwait(false);
        var snapshot = await _sessionMonitor.GetSnapshotAsync(mod, token).ConfigureAwait(false);
        await _dispatcher.InvokeAsync(() =>
        {
            IsGameRunning = snapshot.GameProcessRunning;
            ConnectionReported = snapshot.HasVerifiedConnection;
            SessionEvent = snapshot.LatestConnection is { } connection
                ? $"{connection.Name} - {connection.Evidence}"
                : snapshot.LastLogLine ?? "No connection reported by the mod log.";
            _lastSnapshot = snapshot;
            UpdateSlots(snapshot);
        }).ConfigureAwait(false);
    }

    private void UpdateSlots(SessionSnapshot? snapshot)
    {
        var selfName = string.IsNullOrWhiteSpace(PlayerName) ? "You" : PlayerName.Trim();
        var peerEvidence = snapshot?.HasVerifiedConnection == true;
        var localRole = snapshot?.LocalRole ?? "Unknown";
        Slots[0].SetRole(localRole == "Host" ? "You (host)" : "You (joiner)");
        var peerRole = localRole == "Host" ? "Joiner" : "Host";
        var selfState = PartySlotStates.ForLocal(IsPrepared, IsGameRunning, peerEvidence);
        Slots[0].Set(
            selfName,
            peerEvidence
                ? "Joined session reported by the mod log"
                : IsGameRunning
                    ? "Game running; join unverified"
                    : IsPrepared
                        ? "Join configuration ready"
                        : "Not prepared",
            IsPrepared
                ? "Use the Kindred Charm in-game; the overlay is authoritative"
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
                    "Reported by the mod log",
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
