using CommunityToolkit.Mvvm.ComponentModel;
using SekiroCoopHub.Core.Abstractions;
using SekiroCoopHub.Core.Models;

namespace SekiroCoopHub.ViewModels;

public enum StatusTone
{
    Neutral,
    Success,
    Warning,
    Error,
    Working
}

public abstract partial class ViewModelBase : ObservableObject
{
    protected readonly IAppLogger Logger;

    protected ViewModelBase(IAppLogger logger)
    {
        Logger = logger;
    }

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string busyMessage = "Working...";

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private StatusTone statusTone = StatusTone.Neutral;

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public void SetStatus(string message, StatusTone tone)
    {
        StatusMessage = message;
        StatusTone = tone;
        OnPropertyChanged(nameof(HasStatus));
    }

    public void ClearStatus()
    {
        StatusMessage = string.Empty;
        StatusTone = StatusTone.Neutral;
        OnPropertyChanged(nameof(HasStatus));
    }

    protected async Task RunGuardedAsync(Func<Task> action, string category, string? busyMessage = null)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        BusyMessage = busyMessage ?? "Working...";
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Operation cancelled.", StatusTone.Neutral);
        }
        catch (Exception ex)
        {
            Logger.Error(category, "Command failed.", ex);
            SetStatus(ex.Message, StatusTone.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }
}

public abstract class PageViewModel : ViewModelBase, INavigationAware
{
    protected PageViewModel(IAppLogger logger) : base(logger)
    {
    }

    public abstract string PageKey { get; }
    public abstract string NavLabel { get; }
    public abstract string NavHint { get; }
    public abstract string NavWatermark { get; }
    public abstract string NavGlyph { get; }
    public abstract string NavDescription { get; }
    public abstract string Title { get; }
    public abstract string Subtitle { get; }
    public virtual bool ShowInNav => true;
    public bool IsActive { get; internal set; }

    public virtual Task OnNavigatedToAsync() => Task.CompletedTask;
    public virtual Task OnNavigatedFromAsync() => Task.CompletedTask;

    public void SetPreparedStatus(string message, StatusTone tone) => SetStatus(message, tone);
}

public sealed partial class NavItemViewModel : ObservableObject
{
    public NavItemViewModel(PageViewModel page)
    {
        Key = page.PageKey;
        Label = page.NavLabel;
        Hint = page.NavHint;
        Glyph = page.NavGlyph;
        Description = page.NavDescription;
    }

    public string Key { get; }
    public string Label { get; }
    public string Hint { get; }
    public string Glyph { get; }
    public string Description { get; }

    [ObservableProperty]
    private bool isSelected;
}

public sealed record TransportOption(TransportMode Mode, string Title, string Description);

public sealed class PartySlotViewModel : ObservableObject
{
    public PartySlotViewModel(string role)
    {
        Role = role;
    }

    public string Role { get; private set; }

    public string Ping { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public string Evidence { get; private set; } = string.Empty;
    public bool IsOccupied { get; private set; }
    public bool IsSelf { get; private set; }
    public PartySlotState State { get; private set; } = PartySlotState.Empty;

    public string StateLabel => PartySlotStates.Label(State);

    public StatusTone StateTone => State switch
    {
        PartySlotState.Connected => StatusTone.Success,
        PartySlotState.Connecting => StatusTone.Working,
        PartySlotState.Disconnected => StatusTone.Warning,
        PartySlotState.Unknown => StatusTone.Warning,
        _ => StatusTone.Neutral
    };

    public void SetRole(string role)
    {
        Role = role;
        OnPropertyChanged(nameof(Role));
    }

    public void Set(
        string name,
        string status,
        string evidence,
        bool occupied,
        bool isSelf,
        PartySlotState state,
        string ping = "")
    {
        Name = name;
        Ping = ping;
        Status = status;
        Evidence = evidence;
        IsOccupied = occupied;
        IsSelf = isSelf;
        State = state;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Ping));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Evidence));
        OnPropertyChanged(nameof(IsOccupied));
        OnPropertyChanged(nameof(IsSelf));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateLabel));
        OnPropertyChanged(nameof(StateTone));
    }
}

public sealed class DiagnosticStepViewModel
{
    public DiagnosticStepViewModel(string name, string status, string detail, StatusTone tone)
    {
        Name = name;
        Status = status;
        Detail = detail;
        Tone = tone;
    }

    public string Name { get; }
    public string Status { get; }
    public string Detail { get; }
    public StatusTone Tone { get; }
}
