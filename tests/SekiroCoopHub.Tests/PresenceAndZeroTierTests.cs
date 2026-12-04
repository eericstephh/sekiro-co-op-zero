using System.Net;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Core.Utilities;
using SekiroCoopHub.ModIntegration;
using SekiroCoopHub.Networking;
using Xunit;

namespace SekiroCoopHub.Tests;

public sealed class PresenceAndZeroTierTests
{
    [Theory]
    [InlineData("10.47.0.5", 24, "10.47.0.255")]
    [InlineData("10.47.5.5", 16, "10.47.255.255")]
    [InlineData("192.168.1.20", 26, "192.168.1.63")]
    [InlineData("172.20.0.1", 0, "255.255.255.255")]
    public void Broadcast_is_computed_from_the_zerotier_prefix(string address, int prefix, string expected)
    {
        var broadcast = Ipv4Subnet.Broadcast(IPAddress.Parse(address), prefix);

        Assert.NotNull(broadcast);
        Assert.Equal(expected, broadcast!.ToString());
    }

    [Theory]
    [InlineData("10.47.0.5", 31)]
    [InlineData("10.47.0.5", 32)]
    [InlineData("10.47.0.5", null)]
    public void Broadcast_is_absent_when_the_subnet_has_no_broadcast_address(string address, int? prefix)
    {
        Assert.Null(Ipv4Subnet.Broadcast(IPAddress.Parse(address), prefix));
    }

    [Fact]
    public void SameSubnet_compares_the_masked_network()
    {
        Assert.True(Ipv4Subnet.SameSubnet(
            IPAddress.Parse("10.47.0.5"), IPAddress.Parse("10.47.0.200"), 24));
        Assert.False(Ipv4Subnet.SameSubnet(
            IPAddress.Parse("10.47.0.5"), IPAddress.Parse("10.47.1.5"), 24));
    }

    [Theory]
    [InlineData("STATE : 4 RUNNING", ZeroTierServiceState.Running)]
    [InlineData("STATE : 1 STOPPED", ZeroTierServiceState.Stopped)]
    [InlineData("STATE : 2 START_PENDING", ZeroTierServiceState.Unknown)]
    public void Service_state_is_parsed_from_sc_query(string output, ZeroTierServiceState expected)
    {
        Assert.Equal(expected, ZeroTierService.ParseServiceState(output));
    }

    [Fact]
    public void Missing_service_is_reported_as_not_installed()
    {
        const string output = "The specified service does not exist as an installed service.";
        Assert.Equal(ZeroTierServiceState.NotInstalled, ZeroTierService.ParseServiceState(output));
    }

    [Theory]
    [InlineData("ZeroTier One [38a36f816363a5cc]", "38a36f816363a5cc")]
    [InlineData("ZeroTier One", null)]
    [InlineData(null, null)]
    public void Network_id_is_read_from_the_adapter_name(string? name, string? expected)
    {
        Assert.Equal(expected, ZeroTierService.ParseNetworkId(name));
    }

    [Fact]
    public void Presence_tracker_records_a_host_and_marks_it_joinable()
    {
        var tracker = new PresenceTracker();
        var now = DateTimeOffset.UtcNow;
        var announcement = new PresenceAnnouncement
        {
            PeerId = "peer-host",
            PlayerName = "Wolf",
            Role = "host",
            Address = "10.47.0.5",
            HostAddress = "10.47.0.5",
            HostPort = 28100,
            PasswordRequired = true
        };

        Assert.True(tracker.Observe(announcement, "10.47.0.5", now));

        var snapshot = tracker.Build(now, null, null, listening: true, listenError: null);
        var host = Assert.Single(snapshot.Peers);
        Assert.True(host.IsHost);
        Assert.True(host.PasswordRequired);
        Assert.Equal("10.47.0.5:28100", host.AddressLabel);
        Assert.Single(snapshot.Hosts);
    }

    [Fact]
    public void Presence_tracker_rejects_a_host_without_a_reachable_address()
    {
        var tracker = new PresenceTracker();
        var announcement = new PresenceAnnouncement
        {
            PeerId = "peer-host",
            PlayerName = "Wolf",
            Role = "host",
            Address = "10.47.0.5",
            HostAddress = "127.0.0.1"
        };

        Assert.False(tracker.Observe(announcement, "10.47.0.5", DateTimeOffset.UtcNow));
        Assert.Equal(0, tracker.Count);
    }

    [Fact]
    public void Presence_tracker_drops_peers_after_the_timeout()
    {
        var tracker = new PresenceTracker { PeerTimeout = TimeSpan.FromSeconds(5) };
        var seen = DateTimeOffset.UtcNow;
        Assert.True(tracker.Observe(new PresenceAnnouncement
        {
            PeerId = "peer-1",
            PlayerName = "Sculptor",
            Role = "idle",
            Address = "10.47.0.9"
        }, "10.47.0.9", seen));

        var later = tracker.Build(seen.AddSeconds(6), null, null, listening: true, listenError: null);
        Assert.Empty(later.Peers);
    }

    [Fact]
    public void Presence_snapshot_includes_self_without_duplicating_the_broadcast()
    {
        var tracker = new PresenceTracker();
        var now = DateTimeOffset.UtcNow;
        Assert.True(tracker.Observe(new PresenceAnnouncement
        {
            PeerId = "self",
            PlayerName = "Wolf",
            Role = "idle",
            Address = "10.47.0.5"
        }, "10.47.0.5", now));

        var self = new PresenceSelfState
        {
            PeerId = "self",
            PlayerName = "Wolf",
            Role = PresenceRole.Host,
            HostAddress = "10.47.0.5",
            HostPort = 28100,
            PasswordRequired = true
        };

        var snapshot = tracker.Build(now, self, "10.47.0.5", listening: true, listenError: null);
        var peer = Assert.Single(snapshot.Peers);
        Assert.True(peer.IsSelf);
        Assert.True(peer.IsHost);
        Assert.Equal("You - host", peer.RoleLabel);
    }

    [Fact]
    public void Presence_announcement_round_trips_a_host_payload()
    {
        var self = new PresenceSelfState
        {
            PeerId = "peer-2",
            PlayerName = "Emma",
            Role = PresenceRole.Host,
            HostAddress = "10.47.0.8",
            HostPort = 28200,
            PasswordRequired = true,
            LauncherVersion = "1.0.0",
            GameBuild = "1.06"
        };

        var announcement = PresenceAnnouncement.FromSelf(self, "10.47.0.8");
        Assert.True(announcement.IsValid);
        var peer = announcement.ToPeer(DateTimeOffset.UtcNow);

        Assert.Equal(PresenceRole.Host, peer.Role);
        Assert.Equal(28200, peer.HostPort);
        Assert.True(peer.PasswordRequired);
        Assert.Equal("10.47.0.8:28200", peer.AddressLabel);
    }

    [Fact]
    public void Presence_announcement_rejects_an_unknown_protocol_kind()
    {
        var announcement = new PresenceAnnouncement
        {
            PeerId = "peer-3",
            Kind = "some-other-app",
            Role = "host",
            HostAddress = "10.47.0.8"
        };

        Assert.False(announcement.IsValid);
    }

    [Fact]
    public void Cracked_patch_inspect_refuses_a_missing_dll()
    {
        var service = new CrackedBuildCompatibilityService(new TestLogger());

        var status = service.Inspect(Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N") + ".dll"));

        Assert.Equal(CrackedModPatchState.UnknownFile, status.State);
        Assert.False(status.CanApply);
        Assert.False(status.CanRestore);
    }

    [Fact]
    public void Cracked_patch_inspect_refuses_an_unknown_dll_size()
    {
        using var temp = new TempDir();
        var dll = temp.File("sekiro_coop.dll");
        File.WriteAllBytes(dll, new byte[] { 1, 2, 3, 4 });
        var service = new CrackedBuildCompatibilityService(new TestLogger());

        var status = service.Inspect(dll);

        Assert.Equal(CrackedModPatchState.UnknownFile, status.State);
        Assert.Contains("refuses", status.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(dll));
    }
}
