using SekiroCoopHub.Core.Configuration;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.ModIntegration;
using SekiroCoopHub.ModIntegration.Ini;

namespace SekiroCoopHub.Tests;

public sealed class PlayerCapacityTests
{
    private readonly ModSettingsService _service = new(new TestLogger());

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public async Task HostWriteAcceptsEveryPlayerCountTheModSupports(int players)
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var settings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Steam,
            MaxPlayers = players
        };

        var result = await _service.WriteHostAsync(mod, settings);

        Assert.True(result.Success, result.Error);
        Assert.Contains("max_players", result.WrittenKeys, StringComparer.OrdinalIgnoreCase);
        var document = IniDocument.Parse(await File.ReadAllTextAsync(mod.SettingsPath!));
        Assert.Equal(players.ToString(), document.Get("max_players"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public async Task HostWriteRejectsPlayerCountsOutsideTheModRange(int players)
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var settings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Steam,
            MaxPlayers = players
        };

        var result = await _service.WriteHostAsync(mod, settings);

        Assert.False(result.Success);
        Assert.Contains("2", result.Error, StringComparison.Ordinal);
        Assert.Contains("6", result.Error, StringComparison.Ordinal);
        Assert.False(File.Exists(mod.SettingsPath!));
    }

    [Fact]
    public async Task JoinWriteNeverWritesAPlayerLimit()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var settings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Udp,
            LastHostAddress = "192.168.1.20",
            MaxPlayers = 6
        };

        var result = await _service.WriteJoinAsync(mod, settings);

        Assert.True(result.Success, result.Error);
        Assert.DoesNotContain("max_players", result.WrittenKeys, StringComparer.OrdinalIgnoreCase);
        var document = IniDocument.Parse(await File.ReadAllTextAsync(mod.SettingsPath!));
        Assert.Null(document.Get("max_players"));
    }

    [Fact]
    public async Task HostWriteNeverIntroducesUndocumentedIniKeys()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var settings = new LauncherSettings
        {
            Password = "secret",
            PlayerName = "Wolf",
            DefaultTransport = TransportMode.Udp,
            UdpPort = 28100,
            MaxPlayers = 5
        };

        var result = await _service.WriteHostAsync(mod, settings);

        Assert.True(result.Success, result.Error);
        foreach (var key in result.WrittenKeys)
        {
            var documented = ModIniKeys.NetworkKeys.Contains(key) || ModSettingCatalog.TryGet(key, out _);
            Assert.True(documented, $"'{key}' is not a documented Sekiro Co-op key.");
        }
    }

    [Fact]
    public void LauncherSlotCountStaysBelowTheModMaximum()
    {
        Assert.InRange(AppConstants.LauncherVisibleSlots, AppConstants.MinimumPlayers, AppConstants.MaximumPlayers);
        Assert.True(AppConstants.LauncherVisibleSlots < AppConstants.MaximumPlayers);
    }
}
