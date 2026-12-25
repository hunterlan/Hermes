using Hermes.Core.Models;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

/// <summary>The first <see cref="MaxRows"/> variables of an environment; the rest live in the matrix.</summary>
public sealed record QuickLookSection(IReadOnlyList<QuickLookVariable> Rows, int Total)
{
    /// <summary>Rows a section shows before pointing to the matrix.</summary>
    public const int MaxRows = 5;

    public bool IsEmpty => Rows.Count == 0;
    public int MoreCount => Total - Rows.Count;
    public bool HasMore => MoreCount > 0;
    public string MoreText => $"+{MoreCount} more in the matrix";

    /// <param name="overriddenKeys">Names of variables that something else replaces when a request is sent.</param>
    public static QuickLookSection Of(IReadOnlyList<Variable> variables, IReadOnlySet<string> overriddenKeys) => new(
        variables.Take(MaxRows)
            .Select(variable => new QuickLookVariable(variable.Key, ShownValue(variable), overriddenKeys.Contains(variable.Key)))
            .ToList(),
        variables.Count);

    private static string ShownValue(Variable variable) =>
        variable.Type == VariableType.Secret && variable.EffectiveValue.Length > 0 ? VariableScope.MaskedValue : variable.EffectiveValue;
}
