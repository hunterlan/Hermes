using Hermes.App.ViewModels;
using Hermes.Core.Models;
using Hermes.Core.Storage;

namespace Hermes.App.Tests;

/// <summary>Opens an environment tab and the environments matrix on the same variables, and reads what they saved.</summary>
internal static class EnvironmentTabAndMatrix
{
    public static async Task<EnvironmentModel> CreateStagingAsync(TempWorkspace temp)
    {
        var environment = new EnvironmentModel { Name = "Staging", Variables = [new Variable("a", "a1"), new Variable("b", "b1")] };
        Assert.True(await temp.Workspace.AddEnvironmentAsync(environment));
        return environment;
    }

    public static async Task<(MainWindowViewModel Main, EnvironmentTabViewModel Tab, EnvironmentMatrixTabViewModel Matrix)>
        OpenBothAsync(TempWorkspace temp, EnvironmentModel environment)
    {
        var main = TabTestServices.CreateMain(temp);
        await main.TabHost.OpenEnvironmentAsync(environment);
        await main.TabHost.OpenEnvironmentMatrixAsync();
        return (main, main.Tabs.Items.OfType<EnvironmentTabViewModel>().Single(), main.Tabs.Items.OfType<EnvironmentMatrixTabViewModel>().Single());
    }

    public static MatrixCell CellOf(EnvironmentMatrixTabViewModel matrix, string name, EnvironmentModel environment) =>
        matrix.Rows.Single(r => r.Name == name).Cells.Single(c => c.Column.Model == environment);

    public static VariableRowViewModel RowOf(EnvironmentTabViewModel tab, string key) => tab.Variables.Rows.Single(r => r.Key == key);

    public static void Edit(VariableRowViewModel row, string value)
    {
        row.InitialValue = value;
        row.CurrentValue = value;
    }

    // What the next start of Hermes would load.
    public static List<Variable> OnDisk(TempWorkspace temp, Guid environmentId) =>
        new WorkspaceRepository(temp.Root, null).LoadEnvironments().Single(e => e.Id == environmentId).Variables;

    public static string ValueOnDisk(TempWorkspace temp, EnvironmentModel environment, string key) =>
        OnDisk(temp, environment.Id).Single(v => v.Key == key).EffectiveValue;
}
