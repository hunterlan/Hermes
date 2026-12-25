using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Models;
using static Hermes.App.Tests.EnvironmentTabAndMatrix;

namespace Hermes.App.Tests;

/// <summary>An environment tab saves variables that the matrix shows, then the matrix saves.</summary>
public class MatrixKeepsEnvironmentTabChangesTests
{
    [AvaloniaFact]
    public async Task A_dirty_matrix_keeps_its_edit_and_a_value_saved_in_the_environment_tab()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        CellOf(matrix, "b", environment).Value = "b2";

        Edit(RowOf(tab, "a"), "a2");
        Assert.True(await tab.SaveAsync());
        Assert.True(matrix.IsDirty);
        Assert.Equal("a2", CellOf(matrix, "a", environment).Value);
        Assert.True(await matrix.SaveAsync());

        Assert.Equal("a2", ValueOnDisk(temp, environment, "a"));
        Assert.Equal("b2", ValueOnDisk(temp, environment, "b"));
        Assert.False(matrix.IsDirty);
    }

    [AvaloniaFact]
    public async Task The_matrix_does_not_bring_back_a_variable_deleted_in_the_environment_tab()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var production = new EnvironmentModel { Name = "Production", Variables = [new Variable("a", "pa"), new Variable("b", "pb")] };
        Assert.True(await temp.Workspace.AddEnvironmentAsync(production));
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        CellOf(matrix, "b", production).Value = "pb2";

        RowOf(tab, "a").RemoveCommand.Execute(null);
        Assert.True(await tab.SaveAsync());
        Assert.True(await matrix.SaveAsync());

        Assert.Equal(["b"], OnDisk(temp, environment.Id).Select(v => v.Key));
        Assert.Equal(["pa", "pb2"], OnDisk(temp, production.Id).Select(v => v.Value));
    }

    [AvaloniaFact]
    public async Task An_edited_secret_deleted_in_the_environment_tab_comes_back_as_a_secret()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        environment.Variables[0].Type = VariableType.Secret;
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        CellOf(matrix, "a", environment).Value = "new-secret";

        RowOf(tab, "a").RemoveCommand.Execute(null);
        Assert.True(await tab.SaveAsync());
        Assert.True(CellOf(matrix, "a", environment).IsSecret);
        Assert.True(await matrix.SaveAsync());

        var variable = OnDisk(temp, environment.Id).Single(v => v.Key == "a");
        Assert.Equal(("new-secret", VariableType.Secret), (variable.Value, variable.Type));
    }

    [AvaloniaFact]
    public async Task A_cell_set_to_an_empty_value_stays_set_when_the_environment_tab_saves()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var production = new EnvironmentModel { Name = "Production" };
        Assert.True(await temp.Workspace.AddEnvironmentAsync(production));
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        CellOf(matrix, "a", production).Value = "typed";
        CellOf(matrix, "a", production).Value = "";

        Edit(RowOf(tab, "b"), "b2");
        Assert.True(await tab.SaveAsync());
        Assert.True(await matrix.SaveAsync());

        Assert.Equal("", ValueOnDisk(temp, production, "a"));
    }

    [AvaloniaFact]
    public async Task The_matrix_keeps_a_rename_made_in_the_environment_tab()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        CellOf(matrix, "b", environment).Value = "b2";

        RowOf(tab, "a").Key = "renamed";
        Assert.True(await tab.SaveAsync());
        Assert.True(await matrix.SaveAsync());

        var variables = OnDisk(temp, environment.Id);
        Assert.Equal(["renamed", "b"], variables.Select(v => v.Key));
        Assert.Equal(["a1", "b2"], variables.Select(v => v.EffectiveValue));
    }

    [AvaloniaFact]
    public async Task The_matrix_keeps_its_own_rename_and_a_variable_added_in_the_environment_tab()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        matrix.Rows.Single(r => r.Name == "a").Name = "renamed";

        var placeholder = tab.Variables.Rows.Single(r => r.IsPlaceholder);
        placeholder.Key = "added";
        placeholder.InitialValue = "x";
        Assert.True(await tab.SaveAsync());
        Assert.True(matrix.IsDirty);
        Assert.True(await matrix.SaveAsync());

        Assert.Equal(["added", "b", "renamed"], OnDisk(temp, environment.Id).Select(v => v.Key).Order());
    }

    [AvaloniaFact]
    public async Task A_dirty_matrix_keeps_its_edit_when_an_environment_is_added_or_renamed()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, _, matrix) = await OpenBothAsync(temp, environment);
        CellOf(matrix, "a", environment).Value = "a2";

        var added = await temp.Workspace.CreateEnvironmentAsync("Added");
        environment.Name = "Renamed";
        Assert.True(await temp.Workspace.SaveEnvironmentAsync(environment));

        Assert.Contains(matrix.Columns, c => c.Model == added);
        Assert.Contains(matrix.Columns, c => c.Name == "Renamed");
        Assert.True(matrix.IsDirty);
        Assert.True(await matrix.SaveAsync());
        Assert.Equal("a2", ValueOnDisk(temp, environment, "a"));
    }

    [AvaloniaFact]
    public async Task A_dirty_matrix_keeps_its_rows_while_nothing_changed()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, _, matrix) = await OpenBothAsync(temp, environment);
        CellOf(matrix, "a", environment).Value = "a2";
        var rows = matrix.Rows.ToList();

        matrix.OnVariablesChanged();
        matrix.OnVariablesChanged();

        Assert.Equal(rows, matrix.Rows);
        Assert.Equal("a2", CellOf(matrix, "a", environment).Value);
    }

    [AvaloniaFact]
    public async Task Saving_the_matrix_does_not_set_a_variable_the_environment_does_not_define()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var production = new EnvironmentModel { Name = "Production", Variables = [new Variable("b", "pb")] };
        Assert.True(await temp.Workspace.AddEnvironmentAsync(production));
        var (_, _, matrix) = await OpenBothAsync(temp, environment);
        Assert.False(CellOf(matrix, "a", production).IsSet);

        CellOf(matrix, "a", environment).Value = "a2";
        Assert.True(await matrix.SaveAsync());

        Assert.Equal(["b"], OnDisk(temp, production.Id).Select(v => v.Key));
    }
}
