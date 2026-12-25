using CommunityToolkit.Mvvm.ComponentModel;
using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>One variable in one environment.</summary>
public sealed partial class MatrixCell : ObservableObject
{
    private readonly Action _changed;
    private readonly string _loadedValue;
    private readonly bool _loadedIsSet;

    public MatrixCell(MatrixColumn column, Variable? variable, Action changed)
    {
        Column = column;
        _changed = changed;
        Source = variable;
        _loadedValue = variable?.EffectiveValue ?? "";
        _loadedIsSet = variable is not null;
        IsSecret = variable?.Type == VariableType.Secret;
        Value = variable?.EffectiveValue ?? "";
        IsSet = variable is not null;
    }

    public MatrixColumn Column { get; }

    /// <summary>The variable this cell was loaded from; null when the environment didn't define it.</summary>
    internal Variable? Source { get; }

    /// <summary>True when the user changed the cell since it was loaded; saving writes only those cells.</summary>
    internal bool IsEdited => Value != _loadedValue || IsSet != _loadedIsSet;

    public bool IsSecret { get; private set; }
    public bool IsActiveColumn => Column.IsActive;

    [ObservableProperty] public partial string Value { get; set; }

    /// <summary>The environment defines the variable (possibly empty); otherwise it falls back to globals.</summary>
    [ObservableProperty] public partial bool IsSet { get; set; }

    public string Placeholder => IsSet ? "Empty" : Column.IsGlobals ? "not set" : "inherits Globals";

    /// <summary>Takes over the edit of the cell shown here before the grid was loaded again.</summary>
    internal void TakeEditOf(MatrixCell shown)
    {
        Value = shown.Value;
        // Set apart from the value: a cell set to an empty value has the same text as one that isn't set.
        IsSet = shown.IsSet;
        // With its variable deleted elsewhere, only the shown cell still knows that the value is a secret.
        if (Source is null && shown.IsSecret)
        {
            IsSecret = true;
            OnPropertyChanged(nameof(IsSecret));
        }
    }

    partial void OnIsSetChanged(bool value) => OnPropertyChanged(nameof(Placeholder));

    partial void OnValueChanged(string value)
    {
        IsSet = true;
        _changed();
    }
}
