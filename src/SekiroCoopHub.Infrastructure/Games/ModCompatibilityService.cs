using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class ModCompatibilityService : IModCompatibilityService
{
    public MultiplayerCompatibility Evaluate(GameInstallation game, ModInstallation mod)
    {
        if (mod.Compatibility == ModCompatibility.NotFound || string.IsNullOrWhiteSpace(mod.RootPath))
        {
            return new MultiplayerCompatibility
            {
                State = MultiplayerCompatibilityState.ModNotInstalled,
                Title = "Mod not installed",
                Detail = "Sekiro Co-op is not installed or configured. Choose its folder or install the official release in Mod Manager.",
                Blockers = new[] { "Sekiro Co-op is not installed." }
            };
        }

        if (mod.Compatibility == ModCompatibility.Incomplete ||
            string.IsNullOrWhiteSpace(mod.DllPath) ||
            !File.Exists(mod.DllPath))
        {
            return new MultiplayerCompatibility
            {
                State = MultiplayerCompatibilityState.ModFilesIncomplete,
                Title = "Mod files incomplete",
                Detail = mod.DllDetected
                    ? mod.StatusDetail
                    : "Sekiro Co-op files are missing. Reinstall the official release or choose the folder that contains sekiro_coop.dll.",
                Blockers = new[] { mod.DllDetected ? mod.StatusDetail : "Sekiro Co-op files are missing." }
            };
        }

        if (mod.Compatibility == ModCompatibility.Unverified)
        {
            return new MultiplayerCompatibility
            {
                State = MultiplayerCompatibilityState.ModReleaseUnverified,
                Title = "Mod release unverified",
                Detail = "Mod release unverified. " + mod.StatusDetail + " Modded launch stays blocked.",
                Blockers = new[]
                {
                    "The installed Sekiro Co-op DLL does not match a trusted release entry, so multiplayer compatibility is not claimed."
                }
            };
        }

        if (mod.Compatibility != ModCompatibility.Compatible)
        {
            return new MultiplayerCompatibility
            {
                State = MultiplayerCompatibilityState.ModFilesIncomplete,
                Title = "Mod not usable",
                Detail = mod.StatusDetail,
                Blockers = new[] { mod.StatusDetail }
            };
        }

        if (game.InstallationStatus != GameInstallationStatus.ReadyToLaunch)
        {
            return new MultiplayerCompatibility
            {
                State = MultiplayerCompatibilityState.CompatibilityUnknown,
                Title = "Compatibility unknown",
                Detail = game.InstallationStatusDetail + " Multiplayer compatibility cannot be evaluated.",
                Blockers = new[] { game.InstallationStatusDetail }
            };
        }

        if (game.Compatibility == GameCompatibility.Unsupported)
        {
            return new MultiplayerCompatibility
            {
                State = MultiplayerCompatibilityState.UnsupportedGameVersion,
                Title = "Compatibility unsupported",
                Detail =
                    $"The installed game build was verified as unsupported by Sekiro Co-op ({game.GameBuildDisplay}). " +
                    "The executable may still launch without the mod; multiplayer is unavailable.",
                Blockers = new[] { "The verified game build is not supported by Sekiro Co-op." }
            };
        }

        if (game.Compatibility == GameCompatibility.Supported)
        {
            return new MultiplayerCompatibility
            {
                State = MultiplayerCompatibilityState.Compatible,
                Title = "Compatible",
                Detail =
                    $"A trusted verifier confirmed the installed game build ({game.GameBuildDisplay}) is supported by Sekiro Co-op. " +
                    "Steam running state is not part of this compatibility decision.",
                Blockers = Array.Empty<string>()
            };
        }

        // Cracked installation: build cannot be verified via Steam manifest or catalog.
        // Allow standalone launch; mark multiplayer compatibility as unknown.
        if (game.IsCrackedInstall)
        {
            var metadataNote = game.VersionKnown
                ? $"Windows executable metadata reports {game.VersionDisplay}; this is display metadata, not proof of the game build. "
                : string.Empty;

            return new MultiplayerCompatibility
            {
                State = MultiplayerCompatibilityState.CompatibilityUnknown,
                Title = "Compatibility unknown (cracked)",
                Detail =
                    metadataNote +
                    "Cracked installation detected. The actual game build could not be verified, " +
                    "so multiplayer compatibility is unknown. Standalone launch and me3 mod launch are both available.",
                Blockers = new[]
                {
                    "Multiplayer compatibility is unknown for cracked installations."
                }
            };
        }

        var metadataNote2 = game.VersionKnown
            ? $"Windows executable metadata reports {game.VersionDisplay}; this is display metadata, not proof of the game build. "
            : string.Empty;

        return new MultiplayerCompatibility
        {
            State = MultiplayerCompatibilityState.CompatibilityUnknown,
            Title = "Compatibility unknown",
            Detail =
                metadataNote2 +
                "The actual game build could not be verified, so multiplayer compatibility is unknown. " +
                "Standalone executable launch may still be available.",
            Blockers = new[] { "Multiplayer compatibility is unknown because the actual game build could not be verified." }
        };
    }
}
