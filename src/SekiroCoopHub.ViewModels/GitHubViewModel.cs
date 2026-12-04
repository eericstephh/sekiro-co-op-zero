using CommunityToolkit.Mvvm.Input;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

public sealed partial class GitHubViewModel : PageViewModel
{
    private readonly IShellService _shell;
    private readonly IClipboardService _clipboard;

    public GitHubViewModel(IShellService shell, IClipboardService clipboard, IAppLogger logger) : base(logger)
    {
        _shell = shell;
        _clipboard = clipboard;
    }

    public override string PageKey => "github";
    public override string NavLabel => "GitHub";
    public override string NavHint => "Profile & projects";
    public override string NavWatermark => "GITHUB";
    public override string NavGlyph => "\uE774";
    public override string NavDescription => "eericstephh on GitHub";
    public override string Title => "GitHub";
    public override string Subtitle =>
        "Projects, experiments and releases published by the maker of this launcher.";

    public string Handle => AppConstants.GitHubHandle;
    public string ProfileUrl => AppConstants.GitHubProfileUrl;
    public string ProfileLabel => "github.com/eericstephh";

    [RelayCommand]
    private void OpenProfile() => _shell.OpenUrl(ProfileUrl);

    [RelayCommand]
    private void CopyProfile()
    {
        _clipboard.SetText(ProfileUrl);
        SetStatus("GitHub profile link copied.", StatusTone.Success);
    }
}
