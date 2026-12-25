using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Models;
using Hermes.Core.Variables;

namespace Hermes.App.Tests;

/// <summary>What the environment picker offers and does, without a window.</summary>
public class EnvironmentPickerViewModelTests
{
    private static EnvironmentPickerViewModel CreatePicker(TabsFixture fixture) => new(fixture.Temp.Workspace, fixture.Host);

    private static async Task<EnvironmentModel> AddEnvironmentAsync(TabsFixture fixture, string name, params Variable[] variables)
    {
        var environment = new EnvironmentModel { Name = name, Variables = [.. variables] };
        Assert.True(await fixture.Temp.Workspace.AddEnvironmentAsync(environment));
        return environment;
    }

    [AvaloniaFact]
    public async Task Picking_an_option_makes_its_environment_active()
    {
        using var fixture = new TabsFixture();
        var staging = await AddEnvironmentAsync(fixture, "Staging");
        var picker = CreatePicker(fixture);
        Assert.Equal(["No environment", "Staging"], picker.Options.Select(option => option.Name));
        Assert.Equal("None", picker.ButtonText);

        picker.SelectedOption = picker.Options[1];

        Assert.Same(staging, fixture.Temp.Workspace.ActiveEnvironment);
        Assert.Equal("Staging", picker.ButtonText);
        Assert.True(picker.Options[1].IsActive);

        picker.SelectedOption = picker.Options[0];

        Assert.Null(fixture.Temp.Workspace.ActiveEnvironment);
        Assert.False(picker.HasActiveEnvironment);
    }

    [AvaloniaFact]
    public async Task An_environment_added_or_deleted_elsewhere_changes_the_options_and_keeps_the_choice()
    {
        using var fixture = new TabsFixture();
        var staging = await AddEnvironmentAsync(fixture, "Staging");
        var picker = CreatePicker(fixture);
        picker.SelectedOption = picker.Options[1];

        var production = await AddEnvironmentAsync(fixture, "Production");

        Assert.Equal(3, picker.Options.Count);
        Assert.Same(staging, picker.SelectedOption?.Model);
        Assert.Same(staging, fixture.Temp.Workspace.ActiveEnvironment);

        await fixture.Temp.Workspace.DeleteEnvironmentAsync(production);

        Assert.Equal(2, picker.Options.Count);
        Assert.Same(staging, picker.SelectedOption?.Model);
    }

    [AvaloniaFact]
    public async Task Edit_and_matrix_open_their_tabs()
    {
        using var fixture = new TabsFixture();
        var staging = await AddEnvironmentAsync(fixture, "Staging");
        var picker = CreatePicker(fixture);

        await picker.EditActiveEnvironmentCommand.ExecuteAsync(null);
        Assert.Empty(fixture.Tabs.Items);

        picker.SelectedOption = picker.Options[1];
        await picker.EditActiveEnvironmentCommand.ExecuteAsync(null);
        Assert.Equal(staging.Id, fixture.Tabs.ActiveTab?.EntityId);
        await picker.EditGlobalsCommand.ExecuteAsync(null);
        Assert.Equal(fixture.Temp.Workspace.Globals.Id, fixture.Tabs.ActiveTab?.EntityId);
        await picker.OpenMatrixCommand.ExecuteAsync(null);
        Assert.IsType<EnvironmentMatrixTabViewModel>(fixture.Tabs.ActiveTab);
    }

    [Fact]
    public void A_quick_look_shows_the_first_rows_masks_secrets_and_marks_overridden_ones()
    {
        var variables = Enumerable.Range(1, QuickLookSection.MaxRows + 2).Select(number => new Variable($"v{number}", "x")).ToList();
        variables[0].Type = VariableType.Secret;
        variables[1] = new Variable("v2", "") { Type = VariableType.Secret };

        var section = QuickLookSection.Of(variables, new HashSet<string> { "v3" });

        Assert.Equal(QuickLookSection.MaxRows, section.Rows.Count);
        Assert.Equal(2, section.MoreCount);
        Assert.Equal(VariableScope.MaskedValue, section.Rows[0].Value);
        Assert.True(section.Rows[1].IsEmpty);
        Assert.Equal("v3", Assert.Single(section.Rows, row => row.IsOverridden).Key);
    }
}
