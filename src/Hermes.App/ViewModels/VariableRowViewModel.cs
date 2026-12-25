using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

public sealed partial class VariableRowViewModel(VariableListViewModel owner) : ObservableObject
{
    [ObservableProperty] public partial bool Enabled { get; set; } = true;
    [ObservableProperty] public partial string Key { get; set; } = "";
    [ObservableProperty] public partial string InitialValue { get; set; } = "";
    [ObservableProperty] public partial string CurrentValue { get; set; } = "";
    [ObservableProperty] public partial bool IsSecret { get; set; }
    [ObservableProperty] public partial bool IsRevealed { get; set; }
    [ObservableProperty] public partial bool IsPlaceholder { get; set; }

    /// <summary>Masks secret values unless revealed. Empty string = no masking.</summary>
    public char PasswordChar => IsSecret && !IsRevealed ? '•' : '\0';

    public bool CanRemove => !IsPlaceholder;

    /// <summary>The variable this row was loaded from, as it was then; null for a row the user added.</summary>
    internal VariableBackup? Loaded { get; set; }

    /// <summary>True when the row is new or differs from the variable it was loaded from.</summary>
    internal bool IsEdited => Loaded is null || !Matches(Loaded, ToModel());

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsSecret) or nameof(IsRevealed))
        {
            OnPropertyChanged(nameof(PasswordChar));
        }

        if (e.PropertyName == nameof(IsPlaceholder))
        {
            OnPropertyChanged(nameof(CanRemove));
        }

        if (e.PropertyName is nameof(Enabled) or nameof(Key) or nameof(InitialValue) or nameof(CurrentValue) or nameof(IsSecret))
        {
            owner.OnRowChanged(this);
        }
    }

    [RelayCommand]
    private void Remove() => owner.Remove(this);

    [RelayCommand]
    private void ToggleReveal() => IsRevealed = !IsRevealed;

    public Variable ToModel() => new()
    {
        Enabled = Enabled,
        Key = Key,
        Value = InitialValue,
        // Current value equal to the initial one isn't an override.
        CurrentValue = CurrentValue.Length == 0 || CurrentValue == InitialValue ? null : CurrentValue,
        Type = IsSecret ? VariableType.Secret : VariableType.Default,
    };

    /// <summary>Copies onto the variable only the fields the user changed in this row.</summary>
    internal void ApplyEditsTo(Variable variable)
    {
        var edited = ToModel();
        var loaded = Loaded!;
        if (edited.Enabled != loaded.Enabled)
        {
            variable.Enabled = edited.Enabled;
        }

        if (edited.Key != loaded.Key)
        {
            variable.Key = edited.Key;
        }

        if (edited.Value != loaded.Value)
        {
            variable.Value = edited.Value;
        }

        if (edited.CurrentValue != loaded.CurrentValue)
        {
            variable.CurrentValue = edited.CurrentValue;
        }

        if (edited.Type != loaded.Type)
        {
            variable.Type = edited.Type;
        }
    }

    private static bool Matches(VariableBackup loaded, Variable edited) =>
        edited.Enabled == loaded.Enabled && edited.Key == loaded.Key && edited.Value == loaded.Value
        && edited.CurrentValue == loaded.CurrentValue && edited.Type == loaded.Type;
}
