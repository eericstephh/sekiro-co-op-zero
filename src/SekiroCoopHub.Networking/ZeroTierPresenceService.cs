using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;

namespace SekiroCoopHub.Networking;

/// <summary>
/// Keeps the launcher peer table. It is deliberately independent from sockets so
/// the expiry, validation and self-announcement rules can be tested without a
/// network. Only launcher-presence data lives here; game state is never inferred.
/// </summary>
public sealed class PresenceTracker
{
    private readonly object _gate = new();
    private readonly Dictionary<string, PresencePeer> _peers = new(StringComparer.OrdinalIgnoreCase);

    public TimeSpan PeerTimeout { get; init; } = TimeSpan.FromSeconds(9);

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _peers.Count;
            }
        }
    }

    public bool Contains(string peerId)
    {
        lock (_gate)
        {
            return _peers.ContainsKey(peerId);
        }
    }

    /// <summary>Records an announcement; returns false when it is malformed or stale.</summary>
    public bool Observe(PresenceAnnouncement announcement, string senderAddress, DateTimeOffset now)
    {
        if (announcement is null || !announcement.IsValid)
        {
            return false;
        }

        var peerId = SanitizeToken(announcement.PeerId, 64);
        if (peerId.Length == 0)
        {
            return false;
        }

        var role = announcement.ParsedRole;
        var hostAddress = NormalizeAddress(announcement.HostAddress);
        if (role == PresenceRole.Host && hostAddress is null)
        {
            // A host without a reachable address cannot be joined; listing it would
            // only produce a button that writes a bad endpoint.
            return false;
        }

        var address = NormalizeAddress(announcement.Address) ?? NormalizeAddress(senderAddress) ?? string.Empty;
        var port = announcement.HostPort is >= 1024 and <= 65535
            ? announcement.HostPort
            : LauncherSettings.DefaultUdpPort;
        var maxPlayers = Math.Clamp(announcement.MaxPlayers, AppConstants.MinimumPlayers, AppConstants.MaximumPlayers);
        var peer = new PresencePeer
        {
            PeerId = peerId,
            PlayerName = SanitizeName(announcement.PlayerName),
            Role = role,
            Address = address,
            HostAddress = hostAddress,
            HostPort = port,
            MaxPlayers = maxPlayers,
            PasswordRequired = announcement.PasswordRequired,
            InGame = announcement.InGame,
            LauncherVersion = SanitizeToken(announcement.LauncherVersion, 24),
            GameBuild = SanitizeToken(announcement.GameBuild, 32),
            LastSeenUtc = now
        };

        lock (_gate)
        {
            _peers[peerId] = peer;
        }

        return true;
    }

    /// <summary>Builds a snapshot, dropping peers whose last announcement expired.</summary>
    public PresenceSnapshot Build(
        DateTimeOffset now,
        PresenceSelfState? self,
        string? localAddress,
        bool listening,
        string? listenError,
        int port = PresenceDefaults.Port)
    {
        List<PresencePeer> peers;
        lock (_gate)
        {
            var cutoff = now - PeerTimeout;
            foreach (var stale in _peers.Where(pair => pair.Value.LastSeenUtc < cutoff).Select(pair => pair.Key).ToList())
            {
                _peers.Remove(stale);
            }

            peers = _peers.Values.ToList();
        }

        if (listening && self is not null)
        {
            var peerId = SanitizeToken(self.PeerId, 64);
            if (peerId.Length > 0)
            {
                peers.RemoveAll(p => string.Equals(p.PeerId, peerId, StringComparison.OrdinalIgnoreCase));
                peers.Add(new PresencePeer
                {
                    PeerId = peerId,
                    PlayerName = SanitizeName(self.PlayerName),
                    Role = self.Role,
                    Address = NormalizeAddress(localAddress) ?? string.Empty,
                    HostAddress = self.Role == PresenceRole.Host ? NormalizeAddress(self.HostAddress) : null,
                    HostPort = self.HostPort,
                    MaxPlayers = Math.Clamp(self.MaxPlayers, AppConstants.MinimumPlayers, AppConstants.MaximumPlayers),
                    PasswordRequired = self.PasswordRequired,
                    InGame = self.InGame,
                    LauncherVersion = SanitizeToken(self.LauncherVersion, 24),
                    GameBuild = SanitizeToken(self.GameBuild, 32),
                    LastSeenUtc = now,
                    IsSelf = true
                });
            }
        }

        var ordered = peers
            .OrderByDescending(p => p.IsHost)
            .ThenByDescending(p => p.IsSelf)
            .ThenBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new PresenceSnapshot
        {
            Listening = listening,
            ListenError = listenError,
            LocalAddress = NormalizeAddress(localAddress),
            Port = port,
            LocalRole = self?.Role ?? PresenceRole.Idle,
            Peers = ordered,
            UpdatedUtc = now
        };
    }

    public void Clear()
    {
        lock (_gate)
        {
            _peers.Clear();
        }
    }

    public static string SanitizeName(string? value)
    {
        var clean = new string((value ?? string.Empty)
            .Where(c => !char.IsControl(c))
            .ToArray()).Trim();
        if (clean.Length == 0)
        {
            return "Anonymous";
        }

        return clean.Length <= 64 ? clean : clean[..64];
    }

    public static string SanitizeToken(string? value, int maximum)
    {
        var clean = new string((value ?? string.Empty)
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '+')
            .ToArray()).Trim();
        return clean.Length <= maximum ? clean : clean[..maximum];
    }

    public static string? NormalizeAddress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !IPAddress.TryParse(value.Trim(), out var parsed))
        {
            return null;
        }

        if (IPAddress.IsLoopback(parsed) || parsed.Equals(IPAddress.Any) || parsed.Equals(IPAddress.IPv6Any))
        {
            return null;
        }

        return parsed.ToString();
    }
}

/// <summary>
/// UDP broadcast presence over ZeroTier (and over the LAN when ZeroTier is absent).
/// Announcing costs one small datagram every few seconds; a stopped launcher simply
/// expires from the peer table. There is no relay server and no internet traffic.
/// </summary>
public sealed class ZeroTierPresenceService : IZeroTierPresenceService, IDisposable
{
    private static readonly TimeSpan AnnounceInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AdapterRefreshInterval = TimeSpan.FromSeconds(15);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly INetworkAdapterService _adapters;
    private readonly IAppLogger _logger;
    private readonly PresenceTracker _tracker = new();
    private readonly object _stateGate = new();
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, SeenEndpoint> _seenEndpoints = new(StringComparer.OrdinalIgnoreCase);

    private Socket? _socket;
    private IPEndPoint[] _broadcasts = Array.Empty<IPEndPoint>();
    private PresenceSelfState? _self;
    private string? _localAddress;
    private string? _listenError;
    private long _lastAdapterRefreshTicks;
    private Task? _loop;
    private bool _running;
    private bool _disposed;

    public ZeroTierPresenceService(INetworkAdapterService adapters, IAppLogger logger)
    {
        _adapters = adapters;
        _logger = logger;
    }

    public bool IsRunning
    {
        get
        {
            lock (_stateGate)
            {
                return _running;
            }
        }
    }

    public int Port => PresenceDefaults.Port;

    public async Task<PresenceSnapshot> StartAsync(
        PresenceSelfState self,
        CancellationToken cancellationToken = default)
    {
        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_stateGate)
            {
                _self = self;
                if (_running)
                {
                    return BuildSnapshotLocked();
                }
            }

            await RefreshAdaptersAsync(cancellationToken).ConfigureAwait(false);

            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Broadcast, true);
                socket.Bind(new IPEndPoint(IPAddress.Any, PresenceDefaults.Port));
                socket.ReceiveBufferSize = 64 * 1024;
            }
            catch (SocketException ex)
            {
                socket.Dispose();
                lock (_stateGate)
                {
                    _listenError = $"Presence port {PresenceDefaults.Port} is unavailable: {ex.Message}";
                    _running = false;
                }

                _logger.Warn("Presence", _listenError!);
                return GetSnapshot();
            }

            lock (_stateGate)
            {
                _socket = socket;
                _running = true;
                _listenError = null;
            }

            _loop = Task.WhenAll(ListenLoopAsync(socket, _cts.Token), AnnounceLoopAsync(_cts.Token));
            _logger.Info("Presence", $"Presence channel listening on UDP {PresenceDefaults.Port}.");
            return GetSnapshot();
        }
        finally
        {
            _startGate.Release();
        }
    }

    public Task<PresenceSnapshot> StopAsync()
    {
        Socket? socket;
        lock (_stateGate)
        {
            _running = false;
            socket = _socket;
            _socket = null;
            _broadcasts = Array.Empty<IPEndPoint>();
            _seenEndpoints.Clear();
        }

        try
        {
            socket?.Dispose();
        }
        catch (Exception)
        {
            // Closing a socket twice is harmless.
        }

        _tracker.Clear();
        _logger.Info("Presence", "Presence channel stopped.");
        return Task.FromResult(GetSnapshot());
    }

    public void UpdateSelf(PresenceSelfState self)
    {
        lock (_stateGate)
        {
            _self = self;
        }
    }

    public PresenceSnapshot GetSnapshot()
    {
        lock (_stateGate)
        {
            return BuildSnapshotLocked();
        }
    }

    private PresenceSnapshot BuildSnapshotLocked() =>
        _tracker.Build(
            DateTimeOffset.UtcNow,
            _self,
            _localAddress,
            _running,
            _listenError,
            PresenceDefaults.Port);

    private async Task ListenLoopAsync(Socket socket, CancellationToken token)
    {
        var buffer = new byte[4096];
        EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
        while (!token.IsCancellationRequested)
        {
            try
            {
                var result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, remote, token).ConfigureAwait(false);
                if (result.ReceivedBytes <= 0)
                {
                    continue;
                }

                var announcement = JsonSerializer.Deserialize<PresenceAnnouncement>(
                    buffer.AsSpan(0, result.ReceivedBytes),
                    JsonOptions);
                if (announcement is null || !announcement.IsValid)
                {
                    continue;
                }

                var sender = (result.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? string.Empty;
                string? selfId;
                lock (_stateGate)
                {
                    selfId = _self?.PeerId;
                }

                if (!string.IsNullOrWhiteSpace(selfId) &&
                    string.Equals(selfId, announcement.PeerId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var firstSight = !_tracker.Contains(announcement.PeerId);
                if (_tracker.Observe(announcement, sender, DateTimeOffset.UtcNow))
                {
                    RememberEndpoint(announcement.PeerId, result.RemoteEndPoint as IPEndPoint);
                    if (firstSight)
                    {
                        _logger.Info(
                            "Presence",
                            $"Saw {announcement.ParsedRole} '{announcement.PlayerName}' at " +
                            $"{(string.IsNullOrWhiteSpace(announcement.HostAddress) ? announcement.Address : announcement.HostAddress)}.");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException ex) when (token.IsCancellationRequested)
            {
                _logger.Debug("Presence", $"Receive loop ended: {ex.Message}");
                break;
            }
            catch (Exception ex)
            {
                _logger.Warn("Presence", $"Ignored a presence datagram: {ex.Message}");
            }
        }
    }

    private async Task AnnounceLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var nowTicks = Environment.TickCount64;
                if (nowTicks - _lastAdapterRefreshTicks >= (long)AdapterRefreshInterval.TotalMilliseconds)
                {
                    await RefreshAdaptersAsync(token).ConfigureAwait(false);
                }

                SendAnnouncement();
                await Task.Delay(AnnounceInterval, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.Warn("Presence", "Presence announce loop failed once.", ex);
                try
                {
                    await Task.Delay(AnnounceInterval, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task RefreshAdaptersAsync(CancellationToken token)
    {
        try
        {
            var adapters = await _adapters.GetAdaptersAsync(token).ConfigureAwait(false);
            var usable = adapters.Where(a => a.HasUsableIpv4).ToList();

            // Prefer ZeroTier when it exists: no player names leak onto the physical
            // LAN, and every co-op peer is on the same virtual network.
            var zeroTier = usable
                .Where(a => a.IsZeroTier)
                .OrderByDescending(a => a.ZeroTierConfidence)
                .FirstOrDefault();
            var selected = zeroTier is not null
                ? new[] { zeroTier }
                : usable.Where(a => !a.IsVirtual).ToArray();
            if (selected.Length == 0)
            {
                selected = usable.ToArray();
            }

            var broadcasts = new List<IPEndPoint>();
            foreach (var adapter in selected)
            {
                var broadcast = Ipv4Subnet.Broadcast(adapter.PrimaryIPv4, adapter.PrimaryPrefixLength);
                if (broadcast is null || broadcasts.Any(b => b.Address.Equals(broadcast)))
                {
                    continue;
                }

                broadcasts.Add(new IPEndPoint(broadcast, PresenceDefaults.Port));
            }

            lock (_stateGate)
            {
                _localAddress = zeroTier?.PrimaryIPv4
                                ?? selected.FirstOrDefault()?.PrimaryIPv4
                                ?? usable.FirstOrDefault()?.PrimaryIPv4;
                _broadcasts = broadcasts.ToArray();
                _lastAdapterRefreshTicks = Environment.TickCount64;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warn("Presence", "Could not refresh adapters for the presence channel.", ex);
        }
    }

    private void RememberEndpoint(string peerId, IPEndPoint? endpoint)
    {
        if (endpoint is null || endpoint.Port is < 1024 or > 65535)
        {
            return;
        }

        var key = PresenceTracker.SanitizeToken(peerId, 64);
        if (key.Length == 0)
        {
            return;
        }

        lock (_stateGate)
        {
            if (_seenEndpoints.Count >= 64 && !_seenEndpoints.ContainsKey(key))
            {
                var oldest = _seenEndpoints.OrderBy(pair => pair.Value.SeenUtc).First().Key;
                _seenEndpoints.Remove(oldest);
            }

            _seenEndpoints[key] = new SeenEndpoint(
                new IPEndPoint(endpoint.Address, endpoint.Port),
                DateTimeOffset.UtcNow);
        }
    }

    private void SendAnnouncement()
    {
        PresenceSelfState? self;
        string? address;
        IPEndPoint[] broadcasts;
        IPEndPoint[] unicast;
        Socket? socket;
        lock (_stateGate)
        {
            self = _self;
            address = _localAddress;
            broadcasts = _broadcasts;
            unicast = _seenEndpoints.Values.Select(value => value.Endpoint).ToArray();
            socket = _socket;
        }

        if (socket is null || self is null || string.IsNullOrWhiteSpace(address))
        {
            return;
        }

        if (broadcasts.Length == 0 && unicast.Length == 0)
        {
            return;
        }

        var announcement = PresenceAnnouncement.FromSelf(self, address);
        var payload = JsonSerializer.SerializeToUtf8Bytes(announcement, JsonOptions);
        var targets = broadcasts.Concat(unicast).Distinct().ToArray();
        foreach (var endpoint in targets)
        {
            try
            {
                socket.SendTo(payload, endpoint);
            }
            catch (SocketException ex)
            {
                _logger.Debug("Presence", $"Announcement to {endpoint} failed: {ex.Message}");
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    private sealed record SeenEndpoint(IPEndPoint Endpoint, DateTimeOffset SeenUtc);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already cancelled.
        }

        Socket? socket;
        lock (_stateGate)
        {
            _running = false;
            socket = _socket;
            _socket = null;
        }

        socket?.Dispose();
        _cts.Dispose();
    }
}
