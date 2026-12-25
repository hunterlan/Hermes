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
    public static void Apply(IReadOnlyCollection<MatrixRowEdits> edits, MatrixColumn column)
    {
        var variables = column.Model.Variables;
        var claimed = edits.SelectMany(e => e.Cells.Where(c => c.Cell.Column == column).Select(c => c.Cell.Source))
            .OfType<Variable>().Where(variables.Contains).ToHashSet();
        foreach (var edit in edits.Where(e => e.Name.Length > 0))
        {
            var cell = edit.Cells.First(c => c.Cell.Column == column);
            var source = cell.Cell.Source;
            var variable = source is not null && claimed.Contains(source) ? source : null;
            if (variable is not null && edit.IsRenamed)
            {
                variable.Key = edit.Name;
            }

            if (!cell.IsEdited)
            {
                continue;
            }

            variable ??= variables.FirstOrDefault(v => v.Key == edit.Name && !claimed.Contains(v));
            if (variable is null)
            {
                variable = new Variable(edit.Name, cell.Value) { Type = edit.Row.Type };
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
