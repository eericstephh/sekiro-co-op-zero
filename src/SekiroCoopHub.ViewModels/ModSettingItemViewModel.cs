using CommunityToolkit.Mvvm.ComponentModel;
using SekiroCoopHub.Core.Configuration;

namespace SekiroCoopHub.ViewModels;

public sealed partial class ModSettingItemViewModel : ObservableObject
{
    private bool _synchronizing;

    public ModSettingItemViewModel(ModSettingDefinition definition, string? initialValue)
    {
        Definition = definition;
        ApplyValue(initialValue);
    }

    public ModSettingDefinition Definition { get; }
    public string Key => Definition.Key;
    public string Label => Definition.Label;
    public string Description => Definition.Description;
    public string Section => Definition.Section;
    public bool IsToggle => Definition.Input == ModSettingInput.Toggle;
    public bool IsChoice => Definition.Input == ModSettingInput.Choice;
    public bool IsNumber => Definition.Input == ModSettingInput.Number;
    public bool RequiresRestart => Definition.RequiresRestart;
    public bool HostAuthoritative => Definition.HostAuthoritative;
    public IReadOnlyList<ModSettingChoice> Choices => Definition.Choices ?? Array.Empty<ModSettingChoice>();

    public string RangeLabel => IsNumber ? Definition.RangeLabel : string.Empty;

    public string ScopeNote => HostAuthoritative
        ? "Host's value applies to everyone"
        : Definition.Section == "GAMEPLAY" || Definition.Section == "ADVANCED"
            ? "Set the same value on every PC"
            : "Applies to this PC only";

    public string RestartNote => RequiresRestart ? "Requires a game restart" : string.Empty;

    [ObservableProperty] private bool boolValue;
    [ObservableProperty] private string numberText = string.Empty;
    [ObservableProperty] private ModSettingChoice? selectedChoice;

    partial void OnBoolValueChanged(bool value)
    {
        if (_synchronizing)
        {
            return;
        }

        _synchronizing = true;
        NumberText = value ? "1" : "0";
        _synchronizing = false;
    }

    partial void OnNumberTextChanged(string value)
    {
        if (_synchronizing)
        {
            return;
        }

        if (bool.TryParse(value, out var parsed))
        {
            _synchronizing = true;
            BoolValue = parsed;
            _synchronizing = false;
        }
    }

    partial void OnSelectedChoiceChanged(ModSettingChoice? value)
    {
        if (_synchronizing)
        {
            return;
        }

        _synchronizing = true;
        NumberText = value?.Value ?? string.Empty;
        _synchronizing = false;
    }

    public void ApplyValue(string? raw)
    {
        var normalized = Definition.DefaultValue;
        if (ModSettingCatalog.TryNormalize(Definition, raw, out var value, out _))
        {
            normalized = value;
        }

        _synchronizing = true;
        NumberText = normalized;
        BoolValue = normalized == "1";
        SelectedChoice = Choices.FirstOrDefault(c => c.Value == normalized);
        _synchronizing = false;
    }

    public bool TryGetValue(out string value, out string? error)
    {
        if (IsNumber)
        {
            return ModSettingCatalog.TryNormalize(Definition, NumberText, out value, out error);
        }

        if (IsChoice)
        {
            return ModSettingCatalog.TryNormalize(Definition, SelectedChoice?.Value ?? string.Empty,
                out value, out error);
        }

        value = BoolValue ? "1" : "0";
        error = null;
        return true;
    }

    public string CurrentValue
    {
        get
        {
            if (IsToggle)
            {
                return BoolValue ? "1" : "0";
            }

            return IsChoice ? SelectedChoice?.Value ?? Definition.DefaultValue : NumberText.Trim();
        }
    }
}
