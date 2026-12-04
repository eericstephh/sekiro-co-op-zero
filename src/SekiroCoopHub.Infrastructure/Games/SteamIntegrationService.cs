using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.Infrastructure.Games;

public sealed class SteamIntegrationService : ISteamIntegrationService
{
    private readonly Func<string?> _steamRootProvider;
    private readonly Func<bool> _steamRunningProvider;

    public SteamIntegrationService()
        : this(SteamLocator.FindSteamRoot, () => ProcessQuery.IsRunning("steam"))
    {
    }

    public SteamIntegrationService(
        Func<string?> steamRootProvider,
        Func<bool> steamRunningProvider)
    {
        _steamRootProvider = steamRootProvider;
        _steamRunningProvider = steamRunningProvider;
    }

    public Task<SteamIntegration> InspectAsync(
        GameInstallation game,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var steamRoot = _steamRootProvider();
        var integration = new SteamIntegration
        {
            SteamInstalled = !string.IsNullOrWhiteSpace(steamRoot) && Directory.Exists(steamRoot),
            SteamRunning = _steamRunningProvider(),
            ManifestFound = game.SteamManifestFound,
            SteamRoot = steamRoot,
            ManifestPath = game.SteamManifestPath,
            BuildId = game.SteamBuildId
        };

        return Task.FromResult(integration);
    }
}
