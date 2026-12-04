using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;
using SekiroCoopHub.Infrastructure.Games;
using SekiroCoopHub.Infrastructure.Logging;
using SekiroCoopHub.Infrastructure.Storage;
using SekiroCoopHub.ModIntegration;
using SekiroCoopHub.Networking;
using SekiroCoopHub.Presentation.Services;
using SekiroCoopHub.ViewModels;

namespace SekiroCoopHub.Presentation;

public partial class App : Application
{
    private ServiceProvider? _provider;
    private FileLogger? _logger;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();
        ConfigureServices(services);
        _provider = services.BuildServiceProvider();
        _logger = _provider.GetRequiredService<FileLogger>();

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        _logger.Info("App", $"Sekiro Co-op Zero starting. OS: {Environment.OSVersion}; 64-bit: {Environment.Is64BitProcess}.");

        try
        {
            await EnsureBundledModAsync().ConfigureAwait(true);

            var window = new MainWindow
            {
                DataContext = _provider.GetRequiredService<MainViewModel>()
            };
            MainWindow = window;
            window.Show();
            await EnsureFirewallAsync().ConfigureAwait(true);
            await _provider.GetRequiredService<MainViewModel>().StartMonitoringAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("App", "Startup failed.", ex);
            MessageBox.Show(
                $"Sekiro Co-op Zero could not start.\n\n{ex.Message}\n\nLogs: {_logger.LogDirectory}",
                "Startup failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private async Task EnsureFirewallAsync()
    {
        if (_provider is null)
        {
            return;
        }

        try
        {
            // One UAC prompt on a machine without the rule. Declining only leaves
            // inbound UDP blocked; the launcher keeps working.
            await _provider.GetRequiredService<IFirewallService>()
                .EnsureCoopRulesAsync()
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger?.Warn("Firewall", $"Could not prepare the Windows Firewall rule: {ex.Message}");
        }
    }

    private async Task EnsureBundledModAsync()
    {
        if (_provider is null)
        {
            return;
        }

        try
        {
            var store = _provider.GetRequiredService<IAppSettingsStore>();
            var settings = await store.LoadAsync().ConfigureAwait(true);
            var bootstrap = _provider.GetRequiredService<IBundledModBootstrapService>();
            var installed = await bootstrap
                .EnsureBundledModAsync(settings.ModRootPath)
                .ConfigureAwait(true);

            if (installed is null)
            {
                return;
            }

            var configuredDll = string.IsNullOrWhiteSpace(settings.ModRootPath)
                ? null
                : Path.Combine(settings.ModRootPath, AppConstants.ModDllName);
            if (string.IsNullOrWhiteSpace(settings.ModRootPath) || configuredDll is null ||
                !File.Exists(configuredDll))
            {
                if (!string.Equals(settings.ModRootPath, installed, StringComparison.OrdinalIgnoreCase))
                {
                    settings.ModRootPath = installed;
                    await store.SaveAsync(settings).ConfigureAwait(true);
                    _logger?.Info("ModBootstrap",
                        $"Configured the bundled Sekiro Co-op folder: {installed}");
                }
            }
        }
        catch (Exception ex)
        {
            // The bundled mod is an optional convenience; never block the launcher.
            _logger?.Warn("ModBootstrap", $"Could not prepare the bundled mod: {ex.Message}");
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        var paths = AppPaths.CreateDefault();
        services.AddSingleton(paths);

        services.AddSingleton<FileLogger>();
        services.AddSingleton<IAppLogger>(sp => sp.GetRequiredService<FileLogger>());

        services.AddSingleton<IAppSettingsStore, AppSettingsStore>();
        services.AddSingleton<IGameVersionDetector, GameVersionDetector>();
        services.AddSingleton<IGameBuildCatalogProvider, FileGameBuildCatalogProvider>();
        services.AddSingleton<IGameBuildVerifier, GameBuildVerifier>();
        services.AddSingleton<IGameDetectionService, GameDetectionService>();
        services.AddSingleton<ISteamIntegrationService, SteamIntegrationService>();
        services.AddSingleton<IModCompatibilityService, ModCompatibilityService>();
        services.AddSingleton<IModReleaseCatalogProvider, OfficialModReleaseCatalogProvider>();
        services.AddSingleton<IModReleaseVerifier, ModReleaseVerifier>();
        services.AddSingleton<IModPackageVerifier, ModPackageVerifier>();
        services.AddSingleton<IMe3CandidateProvider, WindowsMe3CandidateProvider>();
        services.AddSingleton<IMe3Locator, Me3Locator>();
        services.AddSingleton<IProcessStarter, SystemProcessStarter>();
        services.AddSingleton<IGameProcessQuery, SystemGameProcessQuery>();
        services.AddSingleton<IProcessRunner, SystemProcessRunner>();
        services.AddSingleton<IStandaloneGameLaunchService, StandaloneGameLaunchService>();
        services.AddSingleton<IModInstallationService, ModInstallationService>();
        services.AddSingleton<IBundledModBootstrapService, BundledModBootstrapService>();
        services.AddSingleton<IModSettingsService, ModSettingsService>();
        services.AddSingleton<IModProfileService, ModProfileService>();
        services.AddSingleton<INetworkAdapterService, NetworkAdapterService>();
        services.AddSingleton<IUdpDiagnosticsService, UdpDiagnosticsService>();
        services.AddSingleton<IZeroTierService, ZeroTierService>();
        services.AddSingleton<IZeroTierPresenceService, ZeroTierPresenceService>();
        services.AddSingleton<IFirewallService, WindowsFirewallService>();
        services.AddSingleton<ICrackedBuildCompatibilityService, CrackedBuildCompatibilityService>();
        services.AddSingleton<ISessionMonitor, SessionMonitor>();
        services.AddSingleton<IGameLaunchService, GameLaunchService>();
        services.AddSingleton<IBackupService, BackupService>();

        services.AddSingleton<WpfUiDispatcher>();
        services.AddSingleton<IUiDispatcher>(sp => sp.GetRequiredService<WpfUiDispatcher>());
        services.AddSingleton<IShellService, ShellService>();
        services.AddSingleton<IFileDialogService, FileDialogService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IUserDialogService, UserDialogService>();

        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<HostGameViewModel>();
        services.AddSingleton<JoinGameViewModel>();
        services.AddSingleton<NetworkSettingsViewModel>();
        services.AddSingleton<ModManagerViewModel>();
        services.AddSingleton<GameSettingsViewModel>();
        services.AddSingleton<LogsViewModel>();
        services.AddSingleton<GitHubViewModel>();
        services.AddSingleton<AboutViewModel>();

        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<HomeViewModel>());
        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<HostGameViewModel>());
        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<JoinGameViewModel>());
        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<NetworkSettingsViewModel>());
        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<ModManagerViewModel>());
        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<GameSettingsViewModel>());
        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<LogsViewModel>());
        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<GitHubViewModel>());
        services.AddSingleton<PageViewModel>(sp => sp.GetRequiredService<AboutViewModel>());

        services.AddSingleton<NavigationService>();
        services.AddSingleton<INavigationService>(sp => sp.GetRequiredService<NavigationService>());
        services.AddSingleton<MainViewModel>();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.Error("Unhandled", "Unhandled UI exception.", e.Exception);
        MessageBox.Show(
            $"An unexpected error occurred and was logged.\n\n{e.Exception.Message}\n\nLogs: {_logger?.LogDirectory}",
            "Sekiro Co-op Zero",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            _logger?.Error("Unhandled", "Unhandled domain exception.", ex);
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.Error("Unhandled", "Unobserved task exception.", e.Exception);
        e.SetObserved();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _provider?.GetService<MainViewModel>()?.Shutdown();
        }
        catch (Exception ex)
        {
            _logger?.Warn("App", "Main view model shutdown failed.", ex);
        }

        _logger?.Info("App", "Sekiro Co-op Zero exiting.");
        _logger?.Dispose();
        _provider?.Dispose();
        base.OnExit(e);
    }
}
