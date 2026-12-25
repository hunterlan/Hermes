using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>
/// The edits in the matrix at the moment a save started. Writes them into the environments, and marks them as saved.
/// </summary>
internal sealed class MatrixEdits(IEnumerable<MatrixRow> rows)
{
    private readonly List<MatrixRowEdits> _rows = rows.Select(row => new MatrixRowEdits(row)).ToList();

    /// <summary>The rows with a name. A row without one isn't saved.</summary>
    private IEnumerable<MatrixRowEdits> NamedRows => _rows.Where(row => row.Name.Length > 0);

    /// <summary>
    /// Changes the variables of <paramref name="column"/>: only the cells and names the user edited. A cell reaches its
    /// variable through the one it was loaded from, so a rename elsewhere or a repeated key can't send it to the wrong
    /// variable; an edited cell whose variable is gone (or never existed) takes an unclaimed variable of that name,
    /// else makes a new one.
    /// </summary>
    public void ApplyTo(MatrixColumn column)
    {
        var variables = column.Model.Variables;
        var claimed = _rows.SelectMany(e => e.Cells.Where(c => c.Cell.Column == column).Select(c => c.Cell.Source))
            .OfType<Variable>().Where(variables.Contains).ToHashSet();
        foreach (var edit in NamedRows)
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

    /// <summary>Remembers the edits as saved, so only what the user changed since then counts as an edit.</summary>
    public void MarkSaved()
    {
        foreach (var row in NamedRows)
        {
            row.MarkSaved();
        }
    }

    /// <summary>True for a row that had no name, so it wasn't saved, and that the user didn't go on with.</summary>
    public bool IsLeftUnnamed(MatrixRow row) => _rows.Any(e => e.Row == row && e.Name.Length == 0 && e.IsUnchanged);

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
