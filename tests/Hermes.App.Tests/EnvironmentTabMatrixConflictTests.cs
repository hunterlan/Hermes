using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Auth;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

/// <summary>An environment tab and the environments matrix are open on the same variables and save in turn.</summary>
public class EnvironmentTabMatrixConflictTests
{
    private static MainWindowViewModel CreateMain(TempWorkspace temp)
    {
        var window = new Window { Width = 800, Height = 600 };
        window.Show();
        var dialogs = new DialogService { Owner = window };
        var sender = new RequestSendService(temp.Workspace, App.Services.GetRequiredService<IRequestExecutor>());
        return new MainWindowViewModel(new TabServices(temp.Workspace, sender, new RequestSaveService(temp.Workspace, dialogs),
            App.Services.GetRequiredService<OAuth2Service>(), dialogs, temp.Settings,
            App.Services.GetRequiredService<HttpClientProvider>(), App.Services.GetRequiredService<ManualService>(), TimeProvider.System));
    }

    private static async Task<EnvironmentModel> CreateStagingAsync(TempWorkspace temp)
    {
        var environment = new EnvironmentModel { Name = "Staging", Variables = [new Variable("a", "a1"), new Variable("b", "b1")] };
        Assert.True(await temp.Workspace.AddEnvironmentAsync(environment));
        return environment;
    }

    private static async Task<(MainWindowViewModel Main, EnvironmentTabViewModel Tab, EnvironmentMatrixTabViewModel Matrix)>
        OpenBothAsync(TempWorkspace temp, EnvironmentModel environment)
    {
        var main = CreateMain(temp);
        await main.OpenEnvironmentAsync(environment);
        await main.OpenEnvironmentMatrixAsync();
        return (main, main.Tabs.OfType<EnvironmentTabViewModel>().Single(), main.Tabs.OfType<EnvironmentMatrixTabViewModel>().Single());
    }

    private static MatrixCell CellOf(EnvironmentMatrixTabViewModel matrix, string name, EnvironmentModel environment) =>
        matrix.Rows.Single(r => r.Name == name).Cells.Single(c => c.Column.Model == environment);

    private static VariableRowViewModel RowOf(EnvironmentTabViewModel tab, string key) => tab.Variables.Rows.Single(r => r.Key == key);

    private static void Edit(VariableRowViewModel row, string value)
    {
        row.InitialValue = value;
        row.CurrentValue = value;
    }

    // What the next start of Hermes would load.
    private static List<Variable> OnDisk(TempWorkspace temp, Guid environmentId) =>
        new WorkspaceRepository(temp.Root, null).LoadEnvironments().Single(e => e.Id == environmentId).Variables;

    private static string ValueOnDisk(TempWorkspace temp, EnvironmentModel environment, string key) =>
        OnDisk(temp, environment.Id).Single(v => v.Key == key).EffectiveValue;

    [AvaloniaFact]
    public async Task A_clean_environment_tab_shows_values_saved_in_the_matrix()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);

        CellOf(matrix, "a", environment).Value = "a2";
        Assert.True(await matrix.SaveAsync());

        Assert.Equal("a2", RowOf(tab, "a").CurrentValue);
        Assert.False(tab.IsDirty);
    }

    [AvaloniaFact]
    public async Task A_clean_globals_tab_shows_values_saved_in_the_matrix()
    {
        using var temp = new TempWorkspace();
        temp.Workspace.Globals.Variables.Add(new Variable("g", "g1"));
        Assert.True(await temp.Workspace.SaveEnvironmentAsync(temp.Workspace.Globals));
        var main = CreateMain(temp);
        await main.OpenEnvironmentAsync(temp.Workspace.Globals);
        await main.OpenEnvironmentMatrixAsync();
        var tab = main.Tabs.OfType<EnvironmentTabViewModel>().Single();
        var matrix = main.Tabs.OfType<EnvironmentMatrixTabViewModel>().Single();

        matrix.Rows.Single(r => r.Name == "g").Cells.Single(c => c.Column.IsGlobals).Value = "g2";
        Assert.True(await matrix.SaveAsync());

        Assert.Equal("g2", RowOf(tab, "g").CurrentValue);
    }

    [AvaloniaFact]
    public async Task A_clean_environment_tab_keeps_its_rows_while_nothing_changed()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, _) = await OpenBothAsync(temp, environment);
        var rows = tab.Variables.Rows.ToList();

        tab.OnVariablesChanged();
        temp.Workspace.ActiveEnvironment = environment;
        Edit(RowOf(tab, "a"), "a2");
        Assert.True(await tab.SaveAsync());
        tab.OnVariablesChanged();

        Assert.Equal(rows, tab.Variables.Rows);
    }

    [AvaloniaFact]
    public async Task An_environment_tab_with_edits_saves_only_what_it_changed()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        Edit(RowOf(tab, "b"), "b2");

        CellOf(matrix, "a", environment).Value = "a2";
        Assert.True(await matrix.SaveAsync());
        Assert.True(await tab.SaveAsync());

        Assert.Equal("a2", ValueOnDisk(temp, environment, "a"));
        Assert.Equal("b2", ValueOnDisk(temp, environment, "b"));
        Assert.Equal("a2", RowOf(tab, "a").CurrentValue);
        Assert.False(tab.IsDirty);
    }

    [AvaloniaFact]
    public async Task An_environment_tab_wins_when_the_matrix_changed_the_same_variable()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        Edit(RowOf(tab, "a"), "from tab");

        CellOf(matrix, "a", environment).Value = "from matrix";
        Assert.True(await matrix.SaveAsync());
        Assert.True(await tab.SaveAsync());

        Assert.Equal("from tab", ValueOnDisk(temp, environment, "a"));
    }

    [AvaloniaFact]
    public async Task An_environment_tab_keeps_a_rename_made_in_the_matrix_and_its_own_value()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        Edit(RowOf(tab, "a"), "a2");

        matrix.Rows.Single(r => r.Name == "a").Name = "renamed";
        Assert.True(await matrix.SaveAsync());
        Assert.True(await tab.SaveAsync());

        var variables = OnDisk(temp, environment.Id);
        Assert.Equal(["renamed", "b"], variables.Select(v => v.Key));
        Assert.Equal("a2", variables[0].EffectiveValue);
    }

    [AvaloniaFact]
    public async Task An_environment_tab_can_delete_a_row_that_the_matrix_also_edited()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        RowOf(tab, "b").RemoveCommand.Execute(null);

        CellOf(matrix, "a", environment).Value = "a2";
        Assert.True(await matrix.SaveAsync());
        Assert.True(await tab.SaveAsync());

        var variable = Assert.Single(OnDisk(temp, environment.Id));
        Assert.Equal(("a", "a2"), (variable.Key, variable.Value));
    }

    [AvaloniaFact]
    public async Task An_environment_tab_keeps_a_variable_added_in_the_matrix_next_to_its_own()
    {
        using var temp = new TempWorkspace();
        var environment = await CreateStagingAsync(temp);
        var (_, tab, matrix) = await OpenBothAsync(temp, environment);
        var placeholder = tab.Variables.Rows.Single(r => r.IsPlaceholder);
        placeholder.Key = "fromTab";
        placeholder.InitialValue = "t";

        matrix.AddVariableCommand.Execute(null);
        var added = matrix.Rows.Last();
        added.Name = "fromMatrix";
        added.Cells.Single(c => c.Column.Model == environment).Value = "m";
        Assert.True(await matrix.SaveAsync());
        Assert.True(await tab.SaveAsync());

        Assert.Equal(["a", "b", "fromMatrix", "fromTab"], OnDisk(temp, environment.Id).Select(v => v.Key).Order());
    }

    [AvaloniaFact]
    public async Task An_environment_tab_changes_only_the_variable_it_edited_when_a_key_occurs_twice()
    {
        using var temp = new TempWorkspace();
        var environment = new EnvironmentModel { Name = "Twice", Variables = [new Variable("k", "first"), new Variable("k", "second")] };
        Assert.True(await temp.Workspace.AddEnvironmentAsync(environment));
        var main = CreateMain(temp);
        await main.OpenEnvironmentAsync(environment);
        var tab = main.Tabs.OfType<EnvironmentTabViewModel>().Single();
        Edit(tab.Variables.Rows[1], "changed");

        Assert.True(await tab.SaveAsync());

        Assert.Equal(["first", "changed"], OnDisk(temp, environment.Id).Select(v => v.Value));
    }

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
