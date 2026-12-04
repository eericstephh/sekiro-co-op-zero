using System.Globalization;
using SekiroCoopHub.Core.Configuration;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.ModIntegration;

namespace SekiroCoopHub.Tests;

public sealed class ModSettingsValidationTests
{
    private static readonly string[] DebugKeys =
    {
        "connection_items", "debug_hotkeys", "enemy_mode", "loopback", "observe"
    };

    private static IEnumerable<ModSettingDefinition> NumericSettings =>
        ModSettingCatalog.All.Where(d => d.Input == ModSettingInput.Number);

    private static string Format(ModSettingDefinition definition, double value) =>
        value.ToString(definition.AllowDecimals ? "0.###" : "0", CultureInfo.InvariantCulture);

    private static ModSettingsService CreateService() => new(new TestLogger());

    [Fact]
    public async Task EveryNumericSettingAcceptsItsMinimumAndMaximum()
    {
        var service = CreateService();
        foreach (var definition in NumericSettings)
        {
            using var temp = new TempDir();
            var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
            var minimum = Format(definition, definition.Minimum);
            var maximum = Format(definition, definition.Maximum);

            var low = await service.WriteGameplayAsync(mod,
                new Dictionary<string, string> { [definition.Key] = minimum });
            Assert.True(low.Success, $"{definition.Key} rejected its minimum: {low.Error}");
            var lowSnapshot = await service.ReadAsync(mod);
            Assert.Equal(minimum, lowSnapshot.Values[definition.Key]);

            var high = await service.WriteGameplayAsync(mod,
                new Dictionary<string, string> { [definition.Key] = maximum });
            Assert.True(high.Success, $"{definition.Key} rejected its maximum: {high.Error}");
            var highSnapshot = await service.ReadAsync(mod);
            Assert.Equal(maximum, highSnapshot.Values[definition.Key]);
        }
    }

    [Fact]
    public async Task EveryNumericSettingRejectsValuesOutsideItsDocumentedRange()
    {
        var service = CreateService();
        foreach (var definition in NumericSettings)
        {
            var step = definition.AllowDecimals ? 0.01 : 1;
            foreach (var invalid in new[] { definition.Minimum - step, definition.Maximum + step })
            {
                using var temp = new TempDir();
                var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };

                var result = await service.WriteGameplayAsync(mod,
                    new Dictionary<string, string> { [definition.Key] = Format(definition, invalid) });

                Assert.False(result.Success, $"{definition.Key} accepted {invalid}");
                Assert.Contains("between", result.Error);
                Assert.False(File.Exists(mod.SettingsPath!));
            }
        }
    }

    [Fact]
    public async Task DecimalSettingsPreserveThreeDecimalPrecision()
    {
        var service = CreateService();
        foreach (var definition in NumericSettings.Where(d => d.AllowDecimals))
        {
            using var temp = new TempDir();
            var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
            var value = Math.Round(definition.Minimum + (definition.Maximum - definition.Minimum) / 3, 3);

            var result = await service.WriteGameplayAsync(mod,
                new Dictionary<string, string> { [definition.Key] = value.ToString("0.000", CultureInfo.InvariantCulture) });

            Assert.True(result.Success, $"{definition.Key}: {result.Error}");
            var snapshot = await service.ReadAsync(mod);
            Assert.Equal(
                value.ToString("0.###", CultureInfo.InvariantCulture),
                snapshot.Values[definition.Key]);
        }
    }

    [Fact]
    public async Task TrailingZerosAreNormalizedWithoutLosingPrecision()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var service = CreateService();

        var result = await service.WriteGameplayAsync(mod, new Dictionary<string, string>
        {
            ["spectate_lock_height"] = "1.230",
            ["spectate_orbit_speed"] = "2.500"
        });

        Assert.True(result.Success, result.Error);
        var snapshot = await service.ReadAsync(mod);
        Assert.Equal("1.23", snapshot.Values["spectate_lock_height"]);
        Assert.Equal("2.5", snapshot.Values["spectate_orbit_speed"]);
    }

    [Fact]
    public async Task DebugKeysAreRejectedByTheWriter()
    {
        using var temp = new TempDir();
        var mod = new ModInstallation { SettingsPath = temp.File(AppConstants.ModSettingsFileName) };
        var service = CreateService();

        foreach (var key in DebugKeys)
        {
            var result = await service.WriteGameplayAsync(mod,
                new Dictionary<string, string> { [key] = "1" });

            Assert.False(result.Success, key);
            Assert.Contains("not a verified", result.Error, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(mod.SettingsPath!));
        }
    }

    [Fact]
    public async Task ApprovedSettingsSurviveANewServiceInstance()
    {
        using var temp = new TempDir();
        var path = temp.File(AppConstants.ModSettingsFileName);
        var mod = new ModInstallation { SettingsPath = path };
        var first = CreateService();

        var host = await first.WriteHostAsync(mod, new LauncherSettings
        {
            Password = "persisted-secret",
            PlayerName = "Wolf",
            DefaultTransport = TransportMode.Udp,
            UdpPort = 28100,
            MaxPlayers = 4
        });
        Assert.True(host.Success, host.Error);
        var gameplay = await first.WriteGameplayAsync(mod, new Dictionary<string, string>
        {
            ["spectate_mouse_sens"] = "2.75",
            ["share_loot"] = "0"
        });
        Assert.True(gameplay.Success, gameplay.Error);

        var reopened = await CreateService().ReadAsync(mod);

        Assert.True(reopened.FileExists);
        Assert.Equal("persisted-secret", reopened.Values["password"]);
        Assert.Equal("4", reopened.Values["max_players"]);
        Assert.Equal("2.75", reopened.Values["spectate_mouse_sens"]);
        Assert.Equal("0", reopened.Values["share_loot"]);
    }
}
