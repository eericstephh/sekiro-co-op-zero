using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

public sealed partial class HomeViewModel : PageViewModel
{
    private readonly IAppSettingsStore _settingsStore;
    private readonly IGameDetectionService _gameDetection;
    private readonly IModInstallationService _modInstallation;
    private readonly IModSettingsService _modSettings;
    private readonly IGameLaunchService _launchService;
    private readonly ISessionMonitor _sessionMonitor;
    private readonly INetworkAdapterService _adapters;
    private readonly IZeroTierService _zeroTier;
    private readonly IZeroTierPresenceService _presence;
    private readonly ICrackedBuildCompatibilityService _crackedPatch;
    private readonly INavigationService _navigation;
    private readonly IShellService _shell;
    private readonly IClipboardService _clipboard;
    private readonly IUserDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;

    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private LauncherSettings _settings = new();
    private GameInstallation? _game;
    private ModInstallation? _mod;
    private SessionSnapshot? _snapshot;
    private ZeroTierStatus? _zeroTierStatus;
    private CrackedModPatchStatus? _patchStatus;
    private CancellationTokenSource? _timerCts;

    public HomeViewModel(
        IAppSettingsStore settingsStore,
        IGameDetectionService gameDetection,
        IModInstallationService modInstallation,
        IModSettingsService modSettings,
        IGameLaunchService launchService,
        ISessionMonitor sessionMonitor,
        INetworkAdapterService adapters,
        IZeroTierService zeroTier,
        IZeroTierPresenceService presence,
        ICrackedBuildCompatibilityService crackedPatch,
        INavigationService navigation,
        IShellService shell,
        IClipboardService clipboard,
        IUserDialogService dialogs,
        IUiDispatcher dispatcher,
        IAppLogger logger) : base(logger)
    {
        _settingsStore = settingsStore;
        _gameDetection = gameDetection;
        _modInstallation = modInstallation;
        _modSettings = modSettings;
        _launchService = launchService;
        _sessionMonitor = sessionMonitor;
        _adapters = adapters;
        _zeroTier = zeroTier;
        _presence = presence;
        _crackedPatch = crackedPatch;
        _navigation = navigation;
        _shell = shell;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
    }

    public override string PageKey => "home";
    public override string NavLabel => "Home";
    public override string NavHint => "Overview";
    public override string NavWatermark => "HOME";
    public override string NavGlyph => "\uE80F";
    public override string NavDescription => "ZeroTier, hosts and status";
    public override string Title => "Home";
    public override string Subtitle => "Connect ZeroTier, see who is online, and join a host.";

    public ObservableCollection<string> GameIssues { get; } = new();

    public ObservableCollection<PartySlotViewModel> Slots { get; } = new(
        Enumerable.Range(0, AppConstants.LauncherVisibleSlots)
            .Select(i => new PartySlotViewModel(i == 0 ? "You" : "Companion")));

    public ObservableCollection<DiscoveredPeerViewModel> OnlinePlayers { get; } = new();
    public ObservableCollection<DiscoveredPeerViewModel> DiscoveredHosts { get; } = new();

    [ObservableProperty] private string gameStatus = "Checking installation...";
    [ObservableProperty] private string gameDetail = string.Empty;
    [ObservableProperty] private StatusTone gameTone = StatusTone.Working;
    [ObservableProperty] private string modStatus = "Checking mod...";
    [ObservableProperty] private string modDetail = string.Empty;
    [ObservableProperty] private StatusTone modTone = StatusTone.Working;
    [ObservableProperty] private string me3Status = "Checking me3...";
    [ObservableProperty] private string steamStatus = "Checking Steam...";
    [ObservableProperty] private string steamDetail =
        "Sekiro Co-op on Steam needs the Steam copy of Sekiro and a running Steam client. The installed game build is verified separately.";
    [ObservableProperty] private string sessionStatus = "No session activity reported.";
    [ObservableProperty] private string lastModEvent = string.Empty;
    [ObservableProperty] private string playerName = string.Empty;
    [ObservableProperty] private bool hasModIssues;
    [ObservableProperty] private bool isGameRunning;
    [ObservableProperty] private bool isOnlineMode;
    [ObservableProperty] private int playerCount;
    [ObservableProperty] private string currentModeTitle = "No session mode saved";
    [ObservableProperty] private string currentModeDetail =
        "Save a host or join setup to record the transport, player target, and UDP port.";
    [ObservableProperty] private string lanAddress = "No LAN IPv4 address";
    [ObservableProperty] private string zeroTierAddress = "No ZeroTier adapter detected";
    [ObservableProperty] private string networkDetail =
        "Recommended addresses come from this PC's adapters. Verify them before sharing.";

    // ZeroTier card
    [ObservableProperty] private string zeroTierStateText = "Checking ZeroTier...";
    [ObservableProperty] private string zeroTierDetail = "Reading the local ZeroTier client...";
    [ObservableProperty] private StatusTone zeroTierTone = StatusTone.Working;
    [ObservableProperty] private string zeroTierNetworkText = "Network not joined";
    [ObservableProperty] private string zeroTierAddressText = "No address";
    [ObservableProperty] private string zeroTierActionLabel = "Connect";
    [ObservableProperty] private bool zeroTierOnline;
    [ObservableProperty] private bool zeroTierInstalled;
    [ObservableProperty] private string transportLabel = "ZeroTier virtual network";
    [ObservableProperty] private string relayLabel = "Direct peer UDP - no relay server";
    [ObservableProperty] private string gamePortLabel = "Mod game port: UDP 28100";

    // Presence / discovered launchers
    [ObservableProperty] private string presenceStatus = "Presence channel is stopped.";
    [ObservableProperty] private string presenceDetail =
        "Start ZeroTier to announce this launcher and see other players on the same network.";
    [ObservableProperty] private StatusTone presenceTone = StatusTone.Neutral;
    [ObservableProperty] private int onlinePlayerCount;
    [ObservableProperty] private int discoveredHostCount;
    [ObservableProperty] private bool hasDiscoveredHosts;

    // Cracked-build compatibility
    [ObservableProperty] private string buildGateTitle = "Checking sekiro.exe...";
    [ObservableProperty] private string buildGateDetail = string.Empty;
    [ObservableProperty] private StatusTone buildGateTone = StatusTone.Neutral;
    [ObservableProperty] private bool showCrackedPatchCard;
    [ObservableProperty] private bool crackedPatchAvailable;
    [ObservableProperty] private bool crackedPatchApplied;
    [ObservableProperty] private string crackedPatchDetail = string.Empty;

    public string Greeting =>
        string.IsNullOrWhiteSpace(PlayerName) ? "Traveler" : PlayerName;

    public bool HasOnlinePlayers => OnlinePlayerCount > 0;

    partial void OnPlayerNameChanged(string value) => OnPropertyChanged(nameof(Greeting));

    partial void OnOnlinePlayerCountChanged(int value) => OnPropertyChanged(nameof(HasOnlinePlayers));

    public override async Task OnNavigatedToAsync()
    {
        await RunGuardedAsync(RefreshCoreAsync, "Home", "Reading ZeroTier and installation state...");
        StartPresenceLoop();
    }

    public override Task OnNavigatedFromAsync()
    {
        StopPresenceLoop();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task RefreshAsync() =>
        await RunGuardedAsync(RefreshCoreAsync, "Home", "Reading ZeroTier and installation state...");

    private async Task RefreshCoreAsync()
    {
        await _refreshGate.WaitAsync().ConfigureAwait(true);
        try
        {
            var settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(settings.PeerId))
            {
                settings.PeerId = Guid.NewGuid().ToString("N");
                await _settingsStore.SaveAsync(settings).ConfigureAwait(true);
            }

            _settings = settings;
            var game = await _gameDetection.DetectAsync(settings).ConfigureAwait(true);
            var mod = await _modInstallation.InspectAsync(settings.ModRootPath, game).ConfigureAwait(true);
            var snapshot = await _sessionMonitor.GetSnapshotAsync(mod).ConfigureAwait(true);
            var me3 = _launchService.ResolveMe3(settings.Me3Path);
            var adapters = await _adapters.GetAdaptersAsync().ConfigureAwait(true);
            var zeroTierStatus = await _zeroTier.GetStatusAsync().ConfigureAwait(true);
            var patch = _crackedPatch.Inspect(mod.DllPath);

            _game = game;
            _mod = mod;
            _snapshot = snapshot;
            _zeroTierStatus = zeroTierStatus;
            _patchStatus = patch;

            var usable = adapters.Where(a => a.HasUsableIpv4).ToList();
            var lan = usable
                          .Where(a => !a.IsVirtual)
                          .OrderByDescending(a => a.IsOperational)
                          .FirstOrDefault()
                      ?? _adapters.PickPreferred(adapters, settings.PreferredAdapterId, settings.PreferZeroTier);
            var zeroTier = usable
                .Where(a => a.IsZeroTier)
                .OrderByDescending(a => a.ZeroTierConfidence)
                .FirstOrDefault();
            var presenceAddress = zeroTier?.PrimaryIPv4
                                  ?? _adapters.PickPreferred(adapters, settings.PreferredAdapterId, settings.PreferZeroTier)?.PrimaryIPv4;
            var self = BuildSelfState(settings, game, snapshot, presenceAddress);
            var presence = _presence.IsRunning
                ? UpdatePresenceSelf(self)
                : await _presence.StartAsync(self).ConfigureAwait(true);
            var transport = settings.DefaultTransport switch
            {
                TransportMode.Steam => "Steam lobby",
                TransportMode.Auto => "Automatic (Steam, then UDP)",
                _ => "Direct UDP / ZeroTier"
            };

            await _dispatcher.InvokeAsync(() =>
            {
                PlayerName = settings.PlayerName;
                TransportLabel = settings.DefaultTransport switch
                {
                    TransportMode.Steam => "Steam lobby",
                    TransportMode.Auto => "Automatic: Steam, then direct UDP",
                    _ => "ZeroTier virtual network"
                };
                RelayLabel = settings.DefaultTransport == TransportMode.Steam
                    ? "Steam relays the lobby; the mod still needs the host's network"
                    : "Direct peer UDP - no relay server in this launcher";
                GamePortLabel = $"Mod game port: UDP {settings.UdpPort}";
                CurrentModeTitle = $"{transport} - {settings.MaxPlayers} player target";
                CurrentModeDetail =
                    $"UDP {settings.UdpPort}. " +
                    (string.IsNullOrWhiteSpace(settings.LastHostAddress)
                        ? string.Empty
                        : $"Last host address {settings.LastHostAddress}. ") +
                    "Saved launcher settings only; the in-game overlay owns the live session.";
                LanAddress = lan?.PrimaryIPv4 is { } lanIp ? $"{lanIp}:{settings.UdpPort}" : "No LAN IPv4 address";
                ZeroTierAddress = zeroTier?.PrimaryIPv4 is { } ztIp
                    ? $"{ztIp}:{settings.UdpPort}"
                    : "No ZeroTier adapter detected";
                NetworkDetail = lan is null && zeroTier is null
                    ? "No usable IPv4 adapter was found. Check the Network page before hosting."
                    : zeroTier is not null && settings.PreferZeroTier
                        ? "ZeroTier is preferred for co-op: share the ZeroTier address. No port forwarding is needed."
                        : "Recommended from this PC's adapters. Verify the address before sharing it.";

                GameStatus = game.StatusTitle;
                GameDetail = game.StatusDetail;
                GameTone = game.Compatibility switch
                {
                    GameCompatibility.Supported => StatusTone.Success,
                    GameCompatibility.Unsupported => StatusTone.Error,
                    GameCompatibility.Unknown => StatusTone.Warning,
                    _ => StatusTone.Warning
                };
                GameIssues.Clear();
                foreach (var issue in game.Issues)
                {
                    GameIssues.Add(issue.Message);
                }

                ModStatus = mod.StatusTitle;
                ModDetail = mod.StatusDetail;
                ModTone = mod.Compatibility == ModCompatibility.Compatible ? StatusTone.Success : StatusTone.Warning;
                HasModIssues = mod.Issues.Any(i => i.Severity is IssueSeverity.Warning or IssueSeverity.Error);

                Me3Status = me3.IsTrusted
                    ? "me3 detected"
                    : me3.RequiresConfirmation ? "me3 found, not confirmed" : "me3 not found";
                SteamStatus = game.IsCrackedInstall ? "Not required (cracked)" : (game.SteamRunning ? "Steam running" : "Steam not running");
                SteamDetail = game.IsCrackedInstall
                    ? "This is a cracked build. Steam is not needed: me3 injects Sekiro Co-op before the game runs, and co-op uses UDP over ZeroTier. Never point this at your normal save."
                    : "Sekiro Co-op on Steam needs the Steam copy of Sekiro and a running Steam client. The installed game build is verified separately.";
                IsGameRunning = snapshot.GameProcessRunning;
                LastModEvent = snapshot.LatestConnection is { } connection
                    ? $"{connection.Name} - {connection.Evidence}"
                    : snapshot.LastLogLine ?? "No mod log entries yet.";
                SessionStatus = snapshot.HasVerifiedConnection
                    ? "Sekiro Co-op's log reports a connection. The in-game overlay is authoritative."
                    : "No connection is reported by the mod log. The launcher does not assume a session.";

                ApplyZeroTierStatus(zeroTierStatus, settings.UdpPort);
                ApplyPresence(presence);
                ApplyCrackedPatchState(game, patch);
                UpdatePartySlots(settings, snapshot);
            }).ConfigureAwait(true);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private PresenceSelfState BuildSelfState(
        LauncherSettings settings,
        GameInstallation game,
        SessionSnapshot snapshot,
        string? presenceAddress)
    {
        var role = snapshot.LocalRole switch
        {
            "Host" => PresenceRole.Host,
            "Joiner" => PresenceRole.Joiner,
            _ => PresenceRole.Idle
        };

        // LastRole is only meaningful while Sekiro is actually running in this
        // process session. Using it at startup would advertise a stale host that
        // nobody can join.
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
            // The mod keeps co-op off without a password; advertising a joinable host
            // would be a false promise.
            role = PresenceRole.Idle;
        }

        return new PresenceSelfState
        {
            PeerId = settings.PeerId,
            PlayerName = string.IsNullOrWhiteSpace(settings.PlayerName) ? "Traveler" : settings.PlayerName.Trim(),
            Role = role,
            HostAddress = role == PresenceRole.Host ? presenceAddress : null,
            HostPort = settings.UdpPort,
            MaxPlayers = settings.MaxPlayers,
            PasswordRequired = !string.IsNullOrWhiteSpace(settings.Password),
            InGame = snapshot.GameProcessRunning,
            LauncherVersion = typeof(HomeViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0",
            GameBuild = game.ExecutableSizeBytes is { } size
                ? size == AppConstants.SupportedSekiroExeSize ? "1.06" : size.ToString()
                : "unknown"
        };
    }

    private PresenceSnapshot UpdatePresenceSelf(PresenceSelfState self)
    {
        _presence.UpdateSelf(self);
        return _presence.GetSnapshot();
    }

    private void ApplyZeroTierStatus(ZeroTierStatus status, int udpPort)
    {
        _zeroTierStatus = status;
        ZeroTierStateText = status.StateLabel;
        ZeroTierDetail = status.Detail;
        ZeroTierTone = status switch
        {
            { IsOnline: true } => StatusTone.Success,
            { IsInstalled: false } => StatusTone.Neutral,
            { ServiceState: ZeroTierServiceState.Running } => StatusTone.Warning,
            _ => StatusTone.Warning
        };
        ZeroTierNetworkText = string.IsNullOrWhiteSpace(status.NetworkId)
            ? "Network not joined"
            : $"Network {status.NetworkId}";
        ZeroTierAddressText = status.IsOnline
            ? $"{status.Address}:{udpPort}"
            : "No address";
        ZeroTierInstalled = status.IsInstalled;
        ZeroTierOnline = status.IsOnline;
        ZeroTierActionLabel = !status.IsInstalled
            ? "Install ZeroTier"
            : status.IsOnline
                ? "Refresh status"
                : "Connect";
    }

    private void ApplyPresence(PresenceSnapshot presence)
    {
        OnlinePlayers.Clear();
        foreach (var peer in presence.Peers)
        {
            OnlinePlayers.Add(new DiscoveredPeerViewModel(peer));
        }

        DiscoveredHosts.Clear();
        foreach (var host in presence.Hosts)
        {
            DiscoveredHosts.Add(new DiscoveredPeerViewModel(host));
        }

        OnlinePlayerCount = presence.Peers.Count;
        DiscoveredHostCount = presence.Hosts.Count;
        HasDiscoveredHosts = presence.Hosts.Count > 0;
        IsOnlineMode = presence.Listening;
        PresenceStatus = !presence.Listening
            ? "Presence offline"
            : presence.Hosts.Count > 0
                ? $"{presence.Hosts.Count} host(s) discovered"
                : "Online - waiting for a host";
        PresenceDetail = presence.Listening
            ? presence.Hosts.Count > 0
                ? $"{presence.Summary} Join fills the host's ZeroTier address; the in-game overlay confirms the real connection."
                : $"{presence.Summary} If a friend is online but not listed, allow SekiroCoopHub through Windows Firewall (Private networks) on both PCs."
            : presence.ListenError ?? "Start ZeroTier and refresh to announce this launcher.";
        PresenceTone = !presence.Listening
            ? presence.ListenError is null ? StatusTone.Neutral : StatusTone.Error
            : presence.Hosts.Count > 0 ? StatusTone.Success : StatusTone.Warning;
    }

    private void ApplyCrackedPatchState(GameInstallation game, CrackedModPatchStatus patch)
    {
        var expected = AppConstants.SupportedSekiroExeSize;
        var size = game.ExecutableSizeBytes;
        if (size is null)
        {
            BuildGateTitle = "sekiro.exe size could not be read";
            BuildGateDetail = $"Sekiro Co-op expects exactly {expected:N0} bytes. If the game launches but the mod turns itself off, check the game folder.";
            BuildGateTone = StatusTone.Warning;
        }
        else if (size == expected)
        {
            BuildGateTitle = "sekiro.exe matches the 1.06 size";
            BuildGateDetail = $"{size:N0} bytes. Sekiro Co-op's version guard is satisfied.";
            BuildGateTone = StatusTone.Success;
        }
        else if (patch.State == CrackedModPatchState.SourceFixed)
        {
            BuildGateTitle = "sekiro.exe differs from the supported 1.06 build";
            BuildGateDetail =
                $"{size:N0} bytes; this Sekiro Co-op build accepts a modified 1.06 executable in its own " +
                "source, so the size difference is expected and no patch is needed.";
            BuildGateTone = StatusTone.Success;
        }
        else
        {
            BuildGateTitle = "sekiro.exe differs from the supported 1.06 build";
            BuildGateDetail =
                $"{size:N0} bytes; Sekiro Co-op expects exactly {expected:N0}. A repack or crack changed the executable, " +
                "so the mod logs \"Wrong Sekiro version\" and turns itself off.";
            BuildGateTone = StatusTone.Warning;
        }

        var brokenPatch = patch.State == CrackedModPatchState.BrokenPatch;
        ShowCrackedPatchCard = game.IsCrackedInstall || patch.IsPatched || brokenPatch ||
                               patch.State == CrackedModPatchState.SourceFixed ||
                               (size is not null && size != expected);
        CrackedPatchAvailable = patch.CanApply && (brokenPatch || (size is not null && size != expected));
        CrackedPatchApplied = patch.IsPatched;
        CrackedPatchDetail = patch.Detail;
    }

    private void UpdatePartySlots(LauncherSettings settings, SessionSnapshot snapshot)
    {
        var selfName = string.IsNullOrWhiteSpace(settings.PlayerName) ? "You" : settings.PlayerName.Trim();
        var roleLabel = snapshot.LocalRole switch
        {
            "Host" => "You (host)",
            "Joiner" => "You (joiner)",
            _ => "You"
        };
        Slots[0].SetRole(roleLabel);
        var peerRole = snapshot.LocalRole == "Joiner" ? "Host" : "Joiner";
        var selfState = PartySlotStates.ForLocal(
            configured: false,
            snapshot.GameProcessRunning,
            snapshot.HasVerifiedConnection);
        Slots[0].Set(
            selfName,
            snapshot.HasVerifiedConnection
                ? "Mod log reports a co-op connection"
                : snapshot.GameProcessRunning
                    ? "Sekiro is running; session unverified"
                    : "Sekiro is not running",
            "Launcher process check / mod log",
            true,
            true,
            selfState);

        var departureShown = false;
        for (var i = 1; i < Slots.Count; i++)
        {
            var peer = snapshot.Peers.ElementAtOrDefault(i - 1);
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
            else if (snapshot.PeerDepartureReported && !departureShown)
            {
                departureShown = true;
                Slots[i].SetRole("Companion");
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
                Slots[i].SetRole("Companion");
                Slots[i].Set("Empty slot", "No connection reported",
                    "Sekiro Co-op log / in-game overlay", false, false, PartySlotState.Empty);
            }
        }

        PlayerCount = Slots.Count(s => s.IsOccupied);
    }

    private void StartPresenceLoop()
    {
        StopPresenceLoop();
        _timerCts = new CancellationTokenSource();
        _ = PresenceLoopAsync(_timerCts.Token);
    }

    private void StopPresenceLoop()
    {
        var cts = _timerCts;
        _timerCts = null;
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already torn down.
        }

        cts.Dispose();
    }

    private async Task PresenceLoopAsync(CancellationToken token)
    {
        var tick = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(2.5), token).ConfigureAwait(false);
                tick++;
                if (tick % 6 == 0)
                {
                    await RefreshSilentlyAsync().ConfigureAwait(false);
                    continue;
                }

                if (tick % 4 == 0)
                {
                    await RefreshZeroTierOnlyAsync().ConfigureAwait(false);
                }

                await RefreshPresenceOnlyAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Page left; the presence service stays running so other launchers can see us.
        }
        catch (Exception ex)
        {
            Logger.Warn("Home", "Home presence loop failed.", ex);
        }
    }

    private async Task RefreshSilentlyAsync()
    {
        if (!await _refreshGate.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            await RefreshCoreAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Warn("Home", "Background refresh failed.", ex);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private async Task RefreshZeroTierOnlyAsync()
    {
        try
        {
            var status = await _zeroTier.GetStatusAsync().ConfigureAwait(false);
            var port = _settings.UdpPort;
            await _dispatcher.InvokeAsync(() => ApplyZeroTierStatus(status, port)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Debug("Home", $"ZeroTier refresh failed: {ex.Message}");
        }
    }

    private async Task RefreshPresenceOnlyAsync()
    {
        try
        {
            if (!_presence.IsRunning)
            {
                return;
            }

            var self = BuildSelfState(
                _settings,
                _game ?? new GameInstallation(),
                _snapshot ?? new SessionSnapshot(),
                _zeroTierStatus?.Address);
            _presence.UpdateSelf(self);
            var presence = _presence.GetSnapshot();
            await _dispatcher.InvokeAsync(() => ApplyPresence(presence)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Debug("Home", $"Presence refresh failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private void Host() => _navigation.Navigate("host");

    [RelayCommand]
    private void Join() => _navigation.Navigate("join");

    [RelayCommand]
    private async Task ConnectZeroTierAsync()
    {
        await RunGuardedAsync(async () =>
        {
            var status = _zeroTierStatus ?? await _zeroTier.GetStatusAsync().ConfigureAwait(true);
            if (!status.IsInstalled)
            {
                _shell.OpenUrl(AppConstants.ZeroTierDownloadUrl);
                SetStatus(
                    "ZeroTier One is not installed. The download page was opened; install it, join your co-op network, then press Refresh.",
                    StatusTone.Warning);
                return;
            }

            var result = await _zeroTier.ConnectAsync().ConfigureAwait(true);
            var after = result.Status ?? await _zeroTier.GetStatusAsync().ConfigureAwait(true);
            await _dispatcher.InvokeAsync(() => ApplyZeroTierStatus(after, _settings.UdpPort)).ConfigureAwait(true);
            SetStatus(result.Message, result.Success ? StatusTone.Success : StatusTone.Warning);

            if (after.IsOnline)
            {
                await RefreshCoreAsync().ConfigureAwait(true);
            }
        }, "ZeroTier", "Connecting ZeroTier...");
    }

    [RelayCommand]
    private async Task OpenZeroTierAsync()
    {
        await RunGuardedAsync(async () =>
        {
            var result = await _zeroTier.OpenControlPanelAsync().ConfigureAwait(true);
            SetStatus(result.Message, result.Success ? StatusTone.Neutral : StatusTone.Warning);
        }, "ZeroTier", "Opening ZeroTier...");
    }

    [RelayCommand]
    private void CopyZeroTierAddress()
    {
        if (_zeroTierStatus?.IsOnline != true || string.IsNullOrWhiteSpace(_zeroTierStatus.Address))
        {
            SetStatus("ZeroTier is not online, so there is no address to copy.", StatusTone.Warning);
            return;
        }

        var endpoint = $"{_zeroTierStatus.Address}:{_settings.UdpPort}";
        _clipboard.SetText(endpoint);
        SetStatus($"Copied {endpoint}.", StatusTone.Success);
    }

    [RelayCommand]
    private async Task JoinDiscoveredHostAsync(DiscoveredPeerViewModel? host)
    {
        if (host is null || !host.CanJoin)
        {
            return;
        }

        var peer = host.Peer;
        await RunGuardedAsync(async () =>
        {
            var settings = _settings;
            if (string.IsNullOrWhiteSpace(settings.PeerId))
            {
                settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            }

            var endpoint = $"{peer.HostAddress}:{peer.HostPort}";
            settings.DefaultTransport = TransportMode.Udp;
            settings.UdpPort = peer.HostPort;
            settings.LastHostAddress = endpoint;
            settings.LastRole = "Joiner";
            settings.AddRecentHost(endpoint);
            await _settingsStore.SaveAsync(settings).ConfigureAwait(true);
            _settings = settings;

            if (string.IsNullOrWhiteSpace(settings.Password))
            {
                SetStatus(
                    $"Host {peer.DisplayName} found at {endpoint}. Enter the shared co-op password on the Join page to continue.",
                    StatusTone.Warning);
                _navigation.Navigate("join");
                return;
            }

            var game = await _gameDetection.DetectAsync(settings).ConfigureAwait(true);
            var mod = await _modInstallation.InspectAsync(settings.ModRootPath, game).ConfigureAwait(true);
            _game = game;
            _mod = mod;

            if (game.InstallationStatus != GameInstallationStatus.ReadyToLaunch)
            {
                SetStatus("The game executable was not found. Choose the game folder in Game Settings.", StatusTone.Error);
                return;
            }

            if (mod.Compatibility != ModCompatibility.Compatible)
            {
                SetStatus("Sekiro Co-op is not ready. Install it in Mod Manager first.", StatusTone.Error);
                return;
            }

            var write = await _modSettings.WriteJoinAsync(mod, settings, game.IsCrackedInstall).ConfigureAwait(true);
            if (!write.Success)
            {
                SetStatus(write.Error ?? "The join settings could not be written.", StatusTone.Error);
                return;
            }

            await _modInstallation.EnsureLauncherProfileAsync(mod).ConfigureAwait(true);
            var result = await _launchService.LaunchAsync(mod, game, settings).ConfigureAwait(true);
            SetStatus(result.Message, result.Status switch
            {
                LaunchStatus.GameProcessDetected => StatusTone.Success,
                LaunchStatus.CommandAccepted => StatusTone.Warning,
                LaunchStatus.Refused => StatusTone.Warning,
                _ => StatusTone.Error
            });

            if (result.Succeeded)
            {
                Logger.Info("Home", $"Joined discovered host {peer.DisplayName} at {endpoint}.");
                await RefreshSilentlyAsync().ConfigureAwait(true);
            }
        }, "Home", $"Joining {peer.DisplayName} at {endpointForStatus(peer)}...");
    }

    private static string endpointForStatus(PresencePeer peer) =>
        string.IsNullOrWhiteSpace(peer.HostAddress) ? peer.Address : $"{peer.HostAddress}:{peer.HostPort}";

    [RelayCommand]
    private async Task ApplyCrackedPatchAsync()
    {
        if (_mod?.DllPath is not { } dllPath)
        {
            SetStatus("Sekiro Co-op is not installed, so there is nothing to patch.", StatusTone.Warning);
            return;
        }

        if (!_dialogs.Confirm(
                "Apply the cracked-build compatibility patch?",
                "This modifies sekiro_coop.dll only: it bypasses the mod's exact exe-size check so a repacked 1.06 " +
                "executable can load it. A verified backup is kept and can be restored from this page. " +
                "It does not patch the game or bypass Steam.\n\nContinue?"))
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            var result = await _crackedPatch.ApplyAsync(dllPath).ConfigureAwait(true);
            SetStatus(
                result.IsPatched
                    ? "Compatibility patch applied. Launch the game and check the mod log; if it still reports a wrong version, the exe is not 1.06 and must be replaced."
                    : result.Detail,
                result.IsPatched ? StatusTone.Success : StatusTone.Error);
            await RefreshCoreAsync().ConfigureAwait(true);
        }, "Cracked build", "Patching sekiro_coop.dll...");
    }

    [RelayCommand]
    private async Task RestoreCrackedPatchAsync()
    {
        if (_mod?.DllPath is not { } dllPath)
        {
            return;
        }

        await RunGuardedAsync(async () =>
        {
            var result = await _crackedPatch.RestoreAsync(dllPath).ConfigureAwait(true);
            SetStatus(
                result.State == CrackedModPatchState.Official
                    ? "The official sekiro_coop.dll was restored."
                    : result.Detail,
                result.State == CrackedModPatchState.Official ? StatusTone.Success : StatusTone.Error);
            await RefreshCoreAsync().ConfigureAwait(true);
        }, "Cracked build", "Restoring sekiro_coop.dll...");
    }

    [RelayCommand]
    private async Task OpenModManagerAsync()
    {
        _navigation.Navigate("mods");
        await Task.CompletedTask;
    }

    [RelayCommand]
    private void OpenNetwork() => _navigation.Navigate("network");

    [RelayCommand]
    private void OpenGameSettings() => _navigation.Navigate("settings");

    [RelayCommand]
    private void OpenLogs() => _navigation.Navigate("logs");

    [RelayCommand]
    private void OpenAbout() => _navigation.Navigate("about");

    [RelayCommand]
    private void OpenModRepository() => _shell.OpenUrl(AppConstants.ModRepositoryUrl);

    [RelayCommand]
    private void OpenMe3Releases() => _shell.OpenUrl(AppConstants.Me3ReleasesUrl);
}
