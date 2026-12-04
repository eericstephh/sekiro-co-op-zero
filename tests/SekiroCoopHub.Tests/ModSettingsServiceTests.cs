using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Configuration;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.ModIntegration;
using SekiroCoopHub.ModIntegration.Ini;

namespace SekiroCoopHub.Tests;

public sealed class ModSettingsServiceTests
{
    private readonly ModSettingsService _service = new(new TestLogger());

    [Fact]
    public async Task HostWriteWritesOnlyVerifiedKeysAndCreatesBackup()
    {
        using var temp = new TempDir();
        var path = temp.File(AppConstants.ModSettingsFileName);
        await File.WriteAllTextAsync(path,
            "; keep me\n[NETWORK]\npassword = old ; inline note\nudp_port = 28100\n");

        var mod = new ModInstallation { SettingsPath = path, Compatibility = ModCompatibility.Compatible };
        var settings = new LauncherSettings
        {
            Password = "shared-secret",
            PlayerName = "Wolf",
            DefaultTransport = TransportMode.Udp,
            UdpPort = 28100,
            MaxPlayers = 4
        };

        var result = await _service.WriteHostAsync(mod, settings);

        Assert.True(result.Success, result.Error);
        Assert.Contains("max_players", result.WrittenKeys, StringComparer.OrdinalIgnoreCase);
        var text = await File.ReadAllTextAsync(path);
        Assert.Contains("; keep me", text, StringComparison.Ordinal);
        Assert.Contains("; inline note", text, StringComparison.Ordinal);
        Assert.Contains("max_players = 4", text, StringComparison.Ordinal);
        Assert.Contains("auto_connect = 0", text, StringComparison.Ordinal);
        Assert.True(File.Exists(path + ".bak"));
        var document = IniDocument.Parse(text);
        Assert.Equal("shared-secret", document.Get("password"));
        Assert.Equal("udp", document.Get("transport"));
        Assert.Equal(string.Empty, document.Get("udp_host_address"));
    }

    [Fact]
    public async Task JoinWriteRejectsHostname()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var settings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Udp,
            LastHostAddress = "host.example.com"
        };

        var result = await _service.WriteJoinAsync(mod, settings);

        Assert.False(result.Success);
        Assert.Contains("IP address", result.Error, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(mod.SettingsPath!));
    }

    [Fact]
    public async Task JoinWriteNormalizesLiteralAddress()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var settings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Udp,
            LastHostAddress = "192.168.1.20:29100"
        };

        var result = await _service.WriteJoinAsync(mod, settings);

        Assert.True(result.Success, result.Error);
        var document = IniDocument.Parse(await File.ReadAllTextAsync(mod.SettingsPath!));
        Assert.Equal("192.168.1.20:29100", document.Get("udp_host_address"));
        Assert.Equal("29100", document.Get("udp_port"));
    }

    [Fact]
    public async Task GameplayWriteRejectsUnverifiedKeyAndNormalizesNumbers()
    {
        using var temp = new TempDir();
        var path = temp.File(AppConstants.ModSettingsFileName);
        var mod = new ModInstallation { SettingsPath = path };

        var invalid = await _service.WriteGameplayAsync(mod,
            new Dictionary<string, string> { ["invented_key"] = "1" });
        Assert.False(invalid.Success);
        Assert.Contains("not a verified", invalid.Error, StringComparison.OrdinalIgnoreCase);

        var valid = await _service.WriteGameplayAsync(mod,
            new Dictionary<string, string>
            {
                ["enemy_health_scaling"] = " 60 ",
                ["share_loot"] = "1"
            });
        Assert.True(valid.Success, valid.Error);
        var document = IniDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal("60", document.Get("enemy_health_scaling"));
        Assert.Equal("1", document.Get("share_loot"));
    }

    [Fact]
    public async Task DecimalSettingsAreValidatedAndWrittenWithoutIntegerRounding()
    {
        using var temp = new TempDir();
        var path = temp.File(AppConstants.ModSettingsFileName);
        var mod = new ModInstallation { SettingsPath = path };

        var result = await _service.WriteGameplayAsync(mod, new Dictionary<string, string>
        {
            ["spectate_mouse_sens"] = "2.75",
            ["spectate_orbit_speed"] = "0.1",
            ["spectate_recenter_s"] = "12.5"
        });

        Assert.True(result.Success, result.Error);
        var document = IniDocument.Parse(await File.ReadAllTextAsync(path));
        Assert.Equal("2.75", document.Get("spectate_mouse_sens"));
        Assert.Equal("0.1", document.Get("spectate_orbit_speed"));
        Assert.Equal("12.5", document.Get("spectate_recenter_s"));
    }

    [Fact]
    public async Task OutOfRangeDecimalIsRejectedWithItsDocumentedBounds()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };

        var result = await _service.WriteGameplayAsync(mod, new Dictionary<string, string>
        {
            ["spectate_mouse_sens"] = "0.05"
        });

        Assert.False(result.Success);
        Assert.Contains("0.1 and 10", result.Error);
        Assert.False(File.Exists(mod.SettingsPath!));
    }

    [Fact]
    public void DebugSettingsAreNotExposedByTheCatalog()
    {
        Assert.DoesNotContain(ModSettingCatalog.All,
            definition => string.Equals(definition.Section, "DEBUG", StringComparison.OrdinalIgnoreCase));
        foreach (var key in new[] { "connection_items", "debug_hotkeys", "enemy_mode", "loopback", "observe" })
        {
            Assert.False(ModSettingCatalog.TryGet(key, out _), key);
        }
    }

    [Fact]
    public async Task GameplayWritePreservesUnknownKeysCommentsAndInlineNotes()
    {
        using var temp = new TempDir();
        var path = temp.File(AppConstants.ModSettingsFileName);
        await File.WriteAllTextAsync(path,
            "; hand written header\n[GAMEPLAY]\nshare_loot = 0\nfuture_key = keep-me\n; note stays\n");

        var mod = new ModInstallation { SettingsPath = path };
        var result = await _service.WriteGameplayAsync(mod, new Dictionary<string, string>
        {
            ["share_loot"] = "1"
        });

        Assert.True(result.Success, result.Error);
        var text = await File.ReadAllTextAsync(path);
        Assert.Contains("; hand written header", text, StringComparison.Ordinal);
        Assert.Contains("future_key = keep-me", text, StringComparison.Ordinal);
        Assert.Contains("; note stays", text, StringComparison.Ordinal);
        Assert.Equal("1", IniDocument.Parse(text).Get("share_loot"));
        Assert.True(File.Exists(path + ".bak"));
    }

    [Fact]
    public async Task DebugSectionStaysFileOnlyAndIsNeverRewrittenOrRemoved()
    {
        using var temp = new TempDir();
        var path = temp.File(AppConstants.ModSettingsFileName);
        const string original =
            "[DEBUG]\nconnection_items = 1\nenemy_mode = 4\n; debug note\n";
        await File.WriteAllTextAsync(path, original);

        var mod = new ModInstallation { SettingsPath = path };
        var result = await _service.WriteGameplayAsync(mod, new Dictionary<string, string>
        {
            ["share_loot"] = "1"
        });

        Assert.True(result.Success, result.Error);
        Assert.DoesNotContain("connection_items", result.WrittenKeys, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("enemy_mode", result.WrittenKeys, StringComparer.OrdinalIgnoreCase);
        var text = await File.ReadAllTextAsync(path);
        Assert.Contains("[DEBUG]", text, StringComparison.Ordinal);
        Assert.Contains("connection_items = 1", text, StringComparison.Ordinal);
        Assert.Contains("enemy_mode = 4", text, StringComparison.Ordinal);
        Assert.Contains("; debug note", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadReportsMissingFileWithoutInventingValues()
    {
        using var temp = new TempDir();
        var snapshot = await _service.ReadAsync(new ModInstallation
        {
            SettingsPath = temp.File(AppConstants.ModSettingsFileName)
        });
        Assert.False(snapshot.FileExists);
        Assert.Empty(snapshot.Values);
        Assert.NotEmpty(snapshot.Warnings);
    }

    [Fact]
    public async Task HostPreparePinsTheTalkPromptFixAndKeepsTheModNativeSessionDefault()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var settings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Udp,
            UdpPort = 28100,
            MaxPlayers = 4
        };

        var result = await _service.WriteHostAsync(mod, settings);

        Assert.True(result.Success, result.Error);
        Assert.Contains("easy_talk_prompt", result.WrittenKeys, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("native_session", result.WrittenKeys, StringComparer.OrdinalIgnoreCase);
        var document = IniDocument.Parse(await File.ReadAllTextAsync(mod.SettingsPath!));
        Assert.Equal("0", document.Get("easy_talk_prompt"));
        Assert.Null(document.Get("native_session"));
    }

    [Fact]
    public async Task CrackedPrepareTurnsTheNativeSessionOffForHostAndJoin()
    {
        using var hostTemp = new TempDir();
        var hostMod = new ModInstallation { SettingsPath = hostTemp.File(AppConstants.ModSettingsFileName) };
        var hostSettings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Udp,
            UdpPort = 28100,
            MaxPlayers = 4
        };

        var host = await _service.WriteHostAsync(hostMod, hostSettings, crackedInstall: true);

        Assert.True(host.Success, host.Error);
        var hostDocument = IniDocument.Parse(await File.ReadAllTextAsync(hostMod.SettingsPath!));
        Assert.Equal("0", hostDocument.Get("native_session"));

        using var joinTemp = new TempDir();
        var joinMod = new ModInstallation { SettingsPath = joinTemp.File(AppConstants.ModSettingsFileName) };
        var joinSettings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Udp,
            LastHostAddress = "192.168.1.20"
        };

        var join = await _service.WriteJoinAsync(joinMod, joinSettings, crackedInstall: true);

        Assert.True(join.Success, join.Error);
        var joinDocument = IniDocument.Parse(await File.ReadAllTextAsync(joinMod.SettingsPath!));
        Assert.Equal("0", joinDocument.Get("native_session"));
    }

    [Fact]
    public async Task SavedGameplayOverridesWinOverThePreparePins()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var settings = new LauncherSettings
        {
            Password = "secret",
            DefaultTransport = TransportMode.Udp,
            UdpPort = 28100,
            MaxPlayers = 4,
            GameplayOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["easy_talk_prompt"] = "1",
                ["native_session"] = "1"
            }
        };

        var result = await _service.WriteHostAsync(mod, settings, crackedInstall: true);

        Assert.True(result.Success, result.Error);
        var document = IniDocument.Parse(await File.ReadAllTextAsync(mod.SettingsPath!));
        Assert.Equal("1", document.Get("easy_talk_prompt"));
        Assert.Equal("1", document.Get("native_session"));
    }

    [Fact]
    public void CatalogShipsTheTalkPromptFixAndCrackedNativeSessionAsDefaults()
    {
        Assert.True(ModSettingCatalog.TryGet("easy_talk_prompt", out var talkPrompt));
        Assert.Equal(ModSettingInput.Toggle, talkPrompt.Input);
        Assert.Equal("0", talkPrompt.DefaultValue);
        Assert.Equal("GAMEPLAY", talkPrompt.Section);
        Assert.True(talkPrompt.RequiresRestart);

        Assert.Equal("0", ModSettingCatalog.EffectiveDefault(talkPrompt, crackedInstall: false));

        Assert.True(ModSettingCatalog.TryGet("native_session", out var nativeSession));
        Assert.Equal("0", ModSettingCatalog.EffectiveDefault(nativeSession, crackedInstall: true));
        Assert.Equal(nativeSession.DefaultValue, ModSettingCatalog.EffectiveDefault(nativeSession, crackedInstall: false));
    }
}
