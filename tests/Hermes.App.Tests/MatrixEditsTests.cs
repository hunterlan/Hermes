using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>What a save of the matrix writes into an environment, without a tab or a workspace.</summary>
public class MatrixEditsTests
{
    private static MatrixColumn ColumnWith(params Variable[] variables) =>
        new(new EnvironmentModel { Name = "Staging", Variables = [.. variables] }, isGlobals: false, isActive: false);

    private static MatrixRow RowOf(MatrixColumn column, string name, Variable? variable)
    {
        var row = new MatrixRow(name, usedBy: 0);
        row.Cells.Add(new MatrixCell(column, variable, () => { }));
        return row;
    }

    [Fact]
    public void Only_edited_cells_are_written()
    {
        var edited = new Variable("a", "a1");
        var untouched = new Variable("b", "b1");
        var column = ColumnWith(edited, untouched);
        var rows = new[] { RowOf(column, "a", edited), RowOf(column, "b", untouched) };
        rows[0].Cells[0].Value = "a2";
        // Changed elsewhere after the matrix was loaded.
        untouched.Value = "b2";

        new MatrixEdits(rows).ApplyTo(column);

        Assert.Equal("a2", edited.Value);
        Assert.Equal("b2", untouched.Value);
    }

    [Fact]
    public void Edits_made_after_the_save_started_are_not_written_and_stay_edits()
    {
        var variable = new Variable("a", "a1");
        var column = ColumnWith(variable);
        var row = RowOf(column, "a", variable);
        row.Cells[0].Value = "a2";
        var edits = new MatrixEdits([row]);
        row.Cells[0].Value = "a3";

        edits.ApplyTo(column);
        edits.MarkSaved();

        Assert.Equal("a2", variable.Value);
        Assert.True(row.Cells[0].IsEdited);
    }

    [Fact]
    public void A_row_without_a_name_is_not_written_and_is_left_unnamed_until_the_user_goes_on_with_it()
    {
        var column = ColumnWith();
        var row = RowOf(column, "", null);
        row.Cells[0].Value = "x";
        var edits = new MatrixEdits([row]);

        edits.ApplyTo(column);

        Assert.Empty(column.Model.Variables);
        Assert.True(edits.IsLeftUnnamed(row));
        row.Name = "named";
        Assert.False(edits.IsLeftUnnamed(row));
    }
}
