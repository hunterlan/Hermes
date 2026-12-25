using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>
/// A variable as it was at one moment. It puts the variable back when a write fails, and it tells later what has
/// changed since the variable was shown.
/// </summary>
internal sealed record VariableBackup(Variable Variable, bool Enabled, string Key, string Value, string? CurrentValue, VariableType Type)
{
    public static VariableBackup Of(Variable variable) =>
        new(variable, variable.Enabled, variable.Key, variable.Value, variable.CurrentValue, variable.Type);

    /// <summary>The fields <paramref name="shown"/> holds, standing for <paramref name="variable"/>.</summary>
    public static VariableBackup Showing(Variable variable, Variable shown) =>
        new(variable, shown.Enabled, shown.Key, shown.Value, shown.CurrentValue, shown.Type);

    /// <summary>True when the variable still has the fields it had when this backup was taken.</summary>
    public bool IsUnchanged => Variable.Enabled == Enabled && Variable.Key == Key && Variable.Value == Value
        && Variable.CurrentValue == CurrentValue && Variable.Type == Type;

    public Variable Restore()
    {
        Variable.Enabled = Enabled;
        Variable.Key = Key;
        Variable.Value = Value;
        Variable.CurrentValue = CurrentValue;
        Variable.Type = Type;
        return Variable;
    }
}
