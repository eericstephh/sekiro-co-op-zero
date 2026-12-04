using System.Text.Json;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Storage;

namespace SekiroCoopHub.Tests;

public sealed class AppSettingsStoreTests
{
    [Fact]
    public async Task SaveAndLoadRoundTripPreservesSettings()
    {
        using var temp = new TempDir();
        var paths = new AppPaths(temp.File("roaming"), temp.File("local"));
        var store = new AppSettingsStore(paths, new TestLogger());
        var settings = new LauncherSettings
        {
            PlayerName = "Wolf",
            Password = "shared-secret",
            DefaultTransport = TransportMode.Udp,
            UdpPort = 29100,
            MaxPlayers = 4,
            LastHostAddress = "192.168.1.20:29100",
            PreferZeroTier = false,
            GameplayOverrides = new Dictionary<string, string> { ["share_loot"] = "1" }
        };
        settings.AddRecentHost("10.0.0.5");

        await store.SaveAsync(settings);
        var loaded = await store.LoadAsync();

        Assert.Equal("Wolf", loaded.PlayerName);
        Assert.Equal("shared-secret", loaded.Password);
        Assert.Equal(TransportMode.Udp, loaded.DefaultTransport);
        Assert.Equal(29100, loaded.UdpPort);
        Assert.Equal(4, loaded.MaxPlayers);
        Assert.Equal("192.168.1.20:29100", loaded.LastHostAddress);
        Assert.False(loaded.PreferZeroTier);
        Assert.Equal("1", loaded.GameplayOverrides["share_loot"]);
        Assert.Contains("10.0.0.5", loaded.RecentHosts);
    }

    [Fact]
    public void NewSettingsPreferZeroTierByDefault()
    {
        Assert.True(new LauncherSettings().PreferZeroTier);
    }

    [Fact]
    public async Task SettingsFileIsProtectedAndDoesNotContainPlaintextPassword()
    {
        using var temp = new TempDir();
        var paths = new AppPaths(temp.File("roaming"), temp.File("local"));
        var store = new AppSettingsStore(paths, new TestLogger());
        await store.SaveAsync(new LauncherSettings { Password = "do-not-print-me", PlayerName = "Wolf" });

        var raw = await File.ReadAllTextAsync(store.SettingsFilePath);
        Assert.DoesNotContain("do-not-print-me", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("Wolf", raw, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(raw);
        Assert.Equal("DPAPI-CurrentUser", document.RootElement.GetProperty("Protection").GetString());
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("Payload").GetString()));
    }

    [Fact]
    public async Task CorruptEnvelopeIsRejectedWithClearError()
    {
        using var temp = new TempDir();
        var paths = new AppPaths(temp.File("roaming"), temp.File("local"));
        var store = new AppSettingsStore(paths, new TestLogger());
        Directory.CreateDirectory(paths.RoamingRoot);
        await File.WriteAllTextAsync(store.SettingsFilePath,
            "{\"Format\":1,\"Protection\":\"plaintext\",\"Payload\":\"abc\"}");

        await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync());
    }

    [Fact]
    public async Task ExportAndImportProtectedCopyWork()
    {
        using var temp = new TempDir();
        var paths = new AppPaths(temp.File("roaming"), temp.File("local"));
        var store = new AppSettingsStore(paths, new TestLogger());
        await store.SaveAsync(new LauncherSettings { Password = "one", PlayerName = "A" });
        var export = temp.File("exported.dat");
        await store.ExportProtectedCopyAsync(export);
        await store.SaveAsync(new LauncherSettings { Password = "two", PlayerName = "B" });

        var imported = await store.ImportProtectedCopyAsync(export);
        Assert.Equal("one", imported.Password);
        Assert.Equal("A", imported.PlayerName);
    }

    [Fact]
    public async Task InvalidStoredValuesAreNormalizedOnLoad()
    {
        using var temp = new TempDir();
        var paths = new AppPaths(temp.File("roaming"), temp.File("local"));
        var store = new AppSettingsStore(paths, new TestLogger());
        await store.SaveAsync(new LauncherSettings { UdpPort = 80, MaxPlayers = 99 });

        var loaded = await store.LoadAsync();
        Assert.Equal(LauncherSettings.DefaultUdpPort, loaded.UdpPort);
        Assert.Equal(LauncherSettings.DefaultMaxPlayers, loaded.MaxPlayers);
    }
}
