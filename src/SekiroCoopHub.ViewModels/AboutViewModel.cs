using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

public sealed partial class AboutViewModel : PageViewModel
{
    private readonly IShellService _shell;

    public AboutViewModel(IShellService shell, IAppLogger logger) : base(logger)
    {
        _shell = shell;
    }

    public override string PageKey => "about";
    public override string NavLabel => "About";
    public override string NavHint => "Project & boundaries";
    public override string NavWatermark => "ABOUT";
    public override string NavGlyph => "\uE946";
    public override string NavDescription => "Scope, security, credits";
    public override string Title => "About";
    public override string Subtitle =>
        "What this launcher does, what it refuses to do, and which claims are actually verified.";

    public string VersionLabel =>
        typeof(AboutViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    public string TargetGame =>
        $"Sekiro {AppConstants.SupportedGameVersion} on Steam, unmodified. This is the mod's upstream target; " +
        "the launcher still verifies the installed build against its trusted catalog.";

    public string ModTarget =>
        $"{AppConstants.ModDisplayName} {AppConstants.OfficialModVersion} — {OfficialModRelease.Provenance}";

    public string ModSettingsSource =>
        $"Settings catalog verified against the official {AppConstants.OfficialModVersion} embedded template " +
        $"and the public {AppConstants.SourceSchemaVersion} source schema.";

    public string PlayerRange =>
        "Sekiro Co-op accepts 2-6 players. The launcher renders four slots without claiming four-player " +
        "connectivity was verified; the mod author reports that 3+ player parties are unit-tested only and were never live-tested.";

    [RelayCommand]
    private void OpenModRepository() => _shell.OpenUrl(AppConstants.ModRepositoryUrl);

    [RelayCommand]
    private void OpenModReadme() => _shell.OpenUrl(AppConstants.ModReadmeUrl);

    [RelayCommand]
    private void OpenModReleases() => _shell.OpenUrl(AppConstants.ModReleasesUrl);

    [RelayCommand]
    private void OpenMe3Releases() => _shell.OpenUrl(AppConstants.Me3ReleasesUrl);

    [RelayCommand]
    private void OpenMe3Documentation() => _shell.OpenUrl(AppConstants.Me3DocumentationUrl);

    [RelayCommand]
    private void OpenSteamStore() => _shell.OpenUrl(AppConstants.SekiroSteamStoreUrl);

    [RelayCommand]
    private void OpenGitHubProfile() => _shell.OpenUrl(AppConstants.GitHubProfileUrl);
}
