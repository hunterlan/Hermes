using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>Copies the user's edits in the matrix into the variables of an environment.</summary>
internal static class MatrixEditApplier
{
    /// <summary>
    /// Changes the variables of <paramref name="column"/>: only the cells and names the user edited. A cell reaches its
    /// variable through the one it was loaded from, so a rename elsewhere or a repeated key can't send it to the wrong
    /// variable; an edited cell whose variable is gone (or never existed) takes an unclaimed variable of that name,
    /// else makes a new one.
    /// </summary>
    public static void Apply(IReadOnlyCollection<MatrixRow> rows, MatrixColumn column)
    {
        var variables = column.Model.Variables;
        var claimed = rows.SelectMany(r => r.Cells.Where(c => c.Column == column).Select(c => c.Source))
            .OfType<Variable>().Where(variables.Contains).ToHashSet();
        foreach (var row in rows.Where(r => r.Name.Trim().Length > 0))
        {
            var cell = row.Cells.First(c => c.Column == column);
            var name = row.Name.Trim();
            var renamed = row.SavedName is not null && name != row.SavedName;
            var variable = cell.Source is not null && claimed.Contains(cell.Source) ? cell.Source : null;
            if (variable is not null && renamed)
            {
                variable.Key = name;
            }

            if (!cell.IsEdited)
            {
                continue;
            }

            variable ??= variables.FirstOrDefault(v => v.Key == name && !claimed.Contains(v));
            if (variable is null)
            {
                variable = new Variable(name, cell.Value) { Type = row.Type };
                variables.Add(variable);
                claimed.Add(variable);
                continue;
            }

            claimed.Add(variable);
            SetEffectiveValue(variable, cell.Value);
        }
    }

    /// <summary>Edits the value the user sees: the local current value if one is set, else the shared one.</summary>
    private static void SetEffectiveValue(Variable variable, string value)
    {
        if (variable.CurrentValue is not null)
        {
            variable.CurrentValue = value;
        }
        else
        {
            variable.Value = value;
        }
    }
}
