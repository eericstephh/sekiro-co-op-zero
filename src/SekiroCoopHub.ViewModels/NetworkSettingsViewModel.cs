using System.Collections.ObjectModel;
using System.Net;
using System.Net.NetworkInformation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.ViewModels;

public sealed partial class NetworkSettingsViewModel : PageViewModel
{
    private readonly IAppSettingsStore _settingsStore;
    private readonly INetworkAdapterService _adapters;
    private readonly IUdpDiagnosticsService _diagnostics;
    private readonly IShellService _shell;
    private readonly IClipboardService _clipboard;
    private readonly IUiDispatcher _dispatcher;
    private LauncherSettings _settings = new();
    private NetworkAdapterInfo? _recommendedLan;
    private NetworkAdapterInfo? _recommendedZeroTier;
    private bool _loading;

    public NetworkSettingsViewModel(
        IAppSettingsStore settingsStore,
        INetworkAdapterService adapters,
        IUdpDiagnosticsService diagnostics,
        IShellService shell,
        IClipboardService clipboard,
        IUiDispatcher dispatcher,
        IAppLogger logger) : base(logger)
    {
        _settingsStore = settingsStore;
        _adapters = adapters;
        _diagnostics = diagnostics;
        _shell = shell;
        _clipboard = clipboard;
        _dispatcher = dispatcher;
    }

    public override string PageKey => "network";
    public override string NavLabel => "Network";
    public override string NavHint => "Adapters & tests";
    public override string NavWatermark => "NETWORK";
    public override string NavGlyph => "\uE968";
    public override string NavDescription => "Adapters, ZeroTier, UDP tests";
    public override string Title => "Network Settings";
    public override string Subtitle => "Choose the adapter the host shares, and test what the launcher can honestly test.";

    public ObservableCollection<NetworkAdapterInfo> Adapters { get; } = new();
    public ObservableCollection<DiagnosticStepViewModel> LocalSteps { get; } = new();
    public ObservableCollection<DiagnosticStepViewModel> ProbeSteps { get; } = new();

    [ObservableProperty] private NetworkAdapterInfo? selectedAdapter;
    [ObservableProperty] private bool preferZeroTier = true;
    [ObservableProperty] private string portText = "28100";
    [ObservableProperty] private string hostAddress = string.Empty;
    [ObservableProperty] private string localSummary = "No local UDP test has been run.";
    [ObservableProperty] private string probeSummary = "No remote UDP probe has been run.";
    [ObservableProperty] private StatusTone localTone = StatusTone.Neutral;
    [ObservableProperty] private StatusTone probeTone = StatusTone.Neutral;
    [ObservableProperty] private string selectedAddressNote = string.Empty;
    [ObservableProperty] private string adapterCountLabel = string.Empty;
    [ObservableProperty] private string recommendedLanAddress = "No LAN IPv4 address";
    [ObservableProperty] private string recommendedZeroTierAddress = "No ZeroTier adapter detected";
    [ObservableProperty] private string recommendationNote =
        "Recommendations come from this PC's adapters. Verify the address before sharing it.";

    public string FirewallNote =>
        "Sekiro Co-op uses UDP (default 28100). With ZeroTier the traffic stays inside the virtual network " +
        "and no router port forwarding is needed; Windows may still prompt when the mod first listens. " +
        "Only turn ZeroTier off when you intentionally host on a plain LAN or expose UDP to the internet: " +
        "internet UDP needs the same port forwarded on the host's router, and UPnP is not guaranteed.";

    public string DiscoveryNote =>
        "Sekiro Co-op itself has no discovery protocol. This launcher adds a small presence broadcast on " +
        "UDP 28110, separate from the mod's UDP 28100 game port: launchers on the same ZeroTier network list " +
        "each other and hosts appear on Home with a Join button. The broadcast never carries game state or the " +
        "co-op password.";

    public string ZeroTierNote =>
        "ZeroTier is the default co-op route: the mod uses UDP over the virtual network, so no router port " +
        "forwarding is needed. Turn this off only when you intentionally host on a plain LAN or expose UDP " +
        "to the internet.";

    public string ProbeNote =>
        "A successful bind only proves the local port is free. A probe proves the local OS accepted a datagram. " +
        "Sekiro Co-op may ignore unknown packets, so silence is inconclusive, not proof that the host is offline.";

    public override async Task OnNavigatedToAsync()
    {
        await RunGuardedAsync(LoadAsync, "Network", "Reading adapters...");
    }

    public override Task OnNavigatedFromAsync() => Task.CompletedTask;

    private async Task LoadAsync()
    {
        _loading = true;
        _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
        PortText = _settings.UdpPort.ToString();
        HostAddress = _settings.LastHostAddress;
        PreferZeroTier = _settings.PreferZeroTier;
        await RefreshAdaptersCoreAsync(_settings.PreferredAdapterId).ConfigureAwait(true);
    }

    private async Task RefreshAdaptersCoreAsync(string? preferredId)
    {
        var adapters = await _adapters.GetAdaptersAsync().ConfigureAwait(true);
        await _dispatcher.InvokeAsync(() =>
        {
            Adapters.Clear();
            foreach (var adapter in adapters)
            {
                Adapters.Add(adapter);
            }

            var preferred = _adapters.PickPreferred(adapters, preferredId, PreferZeroTier);
            SelectedAdapter = preferred;
            AdapterCountLabel = adapters.Count == 0
                ? "No adapters reported a usable IPv4 address."
                : $"{adapters.Count} adapter(s) with an IPv4 address; {adapters.Count(a => a.IsZeroTier)} ZeroTier candidate(s).";
            _loading = false;
            UpdateRecommendations();
            UpdateAddressNote();
        }).ConfigureAwait(true);
    }

    private void UpdateRecommendations()
    {
        var port = int.TryParse(PortText, out var parsed) && parsed is >= 1024 and <= 65535
            ? parsed
            : _settings.UdpPort;
        var usable = Adapters.Where(a => a.HasUsableIpv4).ToList();
        _recommendedLan = usable
                              .Where(a => !a.IsVirtual)
                              .OrderByDescending(a => a.IsOperational)
                              .FirstOrDefault()
                          ?? _adapters.PickPreferred(usable, _settings.PreferredAdapterId, preferZeroTier: false);
        _recommendedZeroTier = usable
            .Where(a => a.IsZeroTier)
            .OrderByDescending(a => a.ZeroTierConfidence)
            .FirstOrDefault();

        RecommendedLanAddress = _recommendedLan?.PrimaryIPv4 is { } lan
            ? $"{lan}:{port}"
            : "No LAN IPv4 address";
        RecommendedZeroTierAddress = _recommendedZeroTier?.PrimaryIPv4 is { } zt
            ? $"{zt}:{port}"
            : "No ZeroTier adapter detected";
        RecommendationNote = _recommendedLan is null && _recommendedZeroTier is null
            ? "No usable IPv4 adapter was found. Check Windows network settings before hosting."
            : "Detected from this PC's adapters. The selected adapter below is the one used for join codes.";
    }

    partial void OnPortTextChanged(string value)
    {
        if (!_loading && Adapters.Count > 0)
        {
            UpdateRecommendations();
        }
    }

    partial void OnSelectedAdapterChanged(NetworkAdapterInfo? value)
    {
        if (!_loading)
        {
            UpdateAddressNote();
        }
    }

    partial void OnPreferZeroTierChanged(bool value)
    {
        if (!_loading)
        {
            SelectedAdapter = _adapters.PickPreferred(Adapters, SelectedAdapter?.Id, value);
            UpdateAddressNote();
        }
    }

    private void UpdateAddressNote()
    {
        if (SelectedAdapter is null)
        {
            SelectedAddressNote = "Select the adapter whose IPv4 address other players should use.";
            return;
        }

        var details = new List<string> { $"{SelectedAdapter.AdapterKind} - {SelectedAdapter.DisplayName}" };
        if (!string.IsNullOrWhiteSpace(SelectedAdapter.PrimaryIPv4))
        {
            details.Add($"IPv4 {SelectedAdapter.PrimaryIPv4}");
        }

        if (!string.IsNullOrWhiteSpace(SelectedAdapter.ZeroTierReason))
        {
            details.Add(SelectedAdapter.ZeroTierReason);
        }

        if (SelectedAdapter.IsVirtual && !SelectedAdapter.IsZeroTier)
        {
            details.Add("Virtual/VPN adapter: verify that remote players can route to this address.");
        }

        SelectedAddressNote = string.Join(" ", details);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await RunGuardedAsync(() => RefreshAdaptersCoreAsync(SelectedAdapter?.Id), "Network",
            "Refreshing network adapters...");
    }

    [RelayCommand]
    private async Task SavePreferenceAsync()
    {
        await RunGuardedAsync(async () =>
        {
            var port = ParsePort();
            if (port is null)
            {
                return;
            }

            _settings.PreferredAdapterId = SelectedAdapter?.Id;
            _settings.UdpPort = port.Value;
            _settings.PreferZeroTier = PreferZeroTier;
            await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
            SetStatus(
                SelectedAdapter is null
                    ? "Preferred adapter cleared. The launcher will choose an adapter automatically."
                    : PreferZeroTier
                        ? $"Saved. ZeroTier is preferred; adapter: {SelectedAdapter.DisplayName}."
                        : $"Saved. Adapter: {SelectedAdapter.DisplayName}; ZeroTier preference is off.",
                StatusTone.Success);
        }, "Network", "Saving network preference...");
    }

    [RelayCommand]
    private async Task RunLocalTestAsync()
    {
        await RunGuardedAsync(async () =>
        {
            var port = ParsePort();
            if (port is null)
            {
                return;
            }

            var result = await _diagnostics
                .TestLocalBindingAsync(port.Value, SelectedAdapter?.PrimaryIPv4)
                .ConfigureAwait(true);
            await _dispatcher.InvokeAsync(() =>
            {
                LocalSteps.Clear();
                foreach (var step in result.Steps)
                {
                    LocalSteps.Add(ToStep(step));
                }

                LocalSummary = result.Summary;
                LocalTone = ToTone(result.Status);
            }).ConfigureAwait(true);

            if (result.Status == DiagnosticStatus.Failed)
            {
                SetStatus(result.Summary, StatusTone.Error);
            }
        }, "Network", "Testing the local UDP port...");
    }

    [RelayCommand]
    private async Task RunProbeAsync()
    {
        await RunGuardedAsync(async () =>
        {
            var port = ParsePort() ?? _settings.UdpPort;
            if (string.IsNullOrWhiteSpace(HostAddress))
            {
                SetStatus("Enter the host's IP address before probing.", StatusTone.Error);
                return;
            }

            var result = await _diagnostics
                .ProbeAsync(HostAddress.Trim(), port, TimeSpan.FromSeconds(3))
                .ConfigureAwait(true);
            await _dispatcher.InvokeAsync(() =>
            {
                ProbeSteps.Clear();
                foreach (var step in result.Steps)
                {
                    ProbeSteps.Add(ToStep(step));
                }

                ProbeSummary = result.Summary;
                ProbeTone = ToTone(result.Status);
            }).ConfigureAwait(true);
            SetStatus(result.Summary, ToTone(result.Status));
        }, "Network", "Probing the host endpoint...");
    }

    [RelayCommand]
    private void CopySelectedAddress()
    {
        if (SelectedAdapter?.PrimaryIPv4 is not { } address)
        {
            SetStatus("The selected adapter has no IPv4 address.", StatusTone.Warning);
            return;
        }

        var port = ParsePort() ?? _settings.UdpPort;
        var endpoint = EndpointParser.Format(IPAddress.Parse(address), port);
        _clipboard.SetText(endpoint);
        SetStatus($"Copied {endpoint}.", StatusTone.Success);
    }

    [RelayCommand]
    private void CopyRecommendedLanAddress() => CopyRecommended(_recommendedLan, RecommendedLanAddress, "LAN");

    [RelayCommand]
    private void CopyRecommendedZeroTierAddress() =>
        CopyRecommended(_recommendedZeroTier, RecommendedZeroTierAddress, "ZeroTier");

    private void CopyRecommended(NetworkAdapterInfo? adapter, string displayed, string label)
    {
        if (adapter?.PrimaryIPv4 is not { } address)
        {
            SetStatus($"No {label} IPv4 address is available to copy.", StatusTone.Warning);
            return;
        }

        _clipboard.SetText(displayed);
        SetStatus($"{label} address copied: {displayed}.", StatusTone.Success);
    }

    [RelayCommand]
    private void OpenAdapterSettings()
    {
        try
        {
            _shell.OpenUrl("ms-settings:network-advancedsettings");
        }
        catch (Exception ex)
        {
            SetStatus($"Could not open Windows network settings: {ex.Message}", StatusTone.Warning);
        }
    }

    [RelayCommand]
    private void OpenFirewallSettings()
    {
        try
        {
            _shell.OpenUrl("ms-settings:windowsdefender");
        }
        catch (Exception ex)
        {
            SetStatus($"Could not open Windows firewall settings: {ex.Message}", StatusTone.Warning);
        }
    }

    [RelayCommand]
    private void CopyDiagnosticsReport()
    {
        var report = BuildDiagnosticsReport();
        _clipboard.SetText(report);
        SetStatus("Network diagnostics copied to the clipboard.", StatusTone.Success);
    }

    private string BuildDiagnosticsReport()
    {
        var lines = new List<string>
        {
            "Sekiro Co-op Zero - network diagnostics",
            $"Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}",
            $"Port: {PortText}",
            $"Selected adapter: {(SelectedAdapter is null ? "none" : SelectedAdapter.DisplayName)}",
            $"Selected IPv4: {SelectedAdapter?.PrimaryIPv4 ?? "none"}",
            $"Recommended LAN: {RecommendedLanAddress}",
            $"Recommended ZeroTier: {RecommendedZeroTierAddress}",
            $"ZeroTier classification: {SelectedAdapter?.ZeroTierConfidence.ToString() ?? "none"}",
            $"Host address entered: {(string.IsNullOrWhiteSpace(HostAddress) ? "none" : HostAddress)}",
            string.Empty,
            "Adapters:"
        };
        foreach (var adapter in Adapters)
        {
            lines.Add(
                $"- {adapter.DisplayName} [{adapter.AdapterKind}] operational={adapter.IsOperational} " +
                $"virtual={adapter.IsVirtual} zeroTier={adapter.ZeroTierConfidence} ipv4={adapter.PrimaryIPv4 ?? "none"}");
        }

        lines.Add(string.Empty);
        lines.Add($"Local test: {LocalSummary}");
        foreach (var step in LocalSteps)
        {
            lines.Add($"  [{step.Status}] {step.Name}: {step.Detail}");
        }

        lines.Add($"Probe: {ProbeSummary}");
        foreach (var step in ProbeSteps)
        {
            lines.Add($"  [{step.Status}] {step.Name}: {step.Detail}");
        }

        lines.Add(string.Empty);
        lines.Add("Note: these tests check UDP reachability only. The launcher presence channel on UDP 28110 is separate, and neither establishes a game session.");
        return string.Join(Environment.NewLine, lines);
    }

    private int? ParsePort()
    {
        if (!int.TryParse(PortText, out var port) || port is < 1024 or > 65535)
        {
            SetStatus("Enter a UDP port between 1024 and 65535.", StatusTone.Error);
            return null;
        }

        return port;
    }

    private static DiagnosticStepViewModel ToStep(DiagnosticStep step) =>
        new(step.Name, step.Status.ToString(), step.Detail, ToTone(step.Status));

    private static StatusTone ToTone(DiagnosticStatus status) => status switch
    {
        DiagnosticStatus.Passed => StatusTone.Success,
        DiagnosticStatus.Warning => StatusTone.Warning,
        DiagnosticStatus.Failed => StatusTone.Error,
        _ => StatusTone.Neutral
    };
}
