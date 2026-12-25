using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.App.ViewModels.Sidebar;
using Hermes.App.Views.Sidebar;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

/// <summary>The Globals row in the environments sidebar is bold, the environments are not.</summary>
public class GlobalsBoldTests
{
    private static WorkspaceService Workspace => App.Services.GetRequiredService<WorkspaceService>();

    [AvaloniaFact]
    public async Task Globals_is_bold_and_environments_are_regular()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var environment = await Workspace.CreateEnvironmentAsync("Bold check " + Guid.NewGuid());
        try
        {
            vm.SelectedPane = SidebarPane.Environments;
            UiTestHelpers.Pump();
            var pane = window.GetVisualDescendants().OfType<EnvironmentsPaneView>().Single();
            var paneViewModel = Assert.IsType<EnvironmentsPaneViewModel>(pane.DataContext);

            Assert.Equal(FontWeight.SemiBold, NameText(pane, paneViewModel.Items.Single(item => item.IsGlobals)).FontWeight);
            Assert.Equal(FontWeight.Normal, NameText(pane, paneViewModel.Items.Single(item => item.Model == environment)).FontWeight);
        }
        finally
        {
            await Workspace.DeleteEnvironmentAsync(environment);
            window.Close();
        }
    }

    private static TextBlock NameText(EnvironmentsPaneView pane, EnvironmentItemViewModel item) =>
        pane.GetVisualDescendants().OfType<TextBlock>().Single(text => ReferenceEquals(text.DataContext, item) && text.Text == item.Name);
}
