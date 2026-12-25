using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Hermes.App.Controls;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.App.Views;
using Hermes.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

/// <summary>Pins the sizes of the request/response splitter, the response pane's margins and the code editor's padding.</summary>
public class SizeTokenLayoutTests
{
    private const double SplitterSize = 9;

    [AvaloniaFact]
    public void The_splitter_has_the_same_size_and_the_response_the_same_margin_in_both_layouts()
    {
        var settings = App.Services.GetRequiredService<SettingsService>();
        var (window, _) = UiTestHelpers.ShowMainWindow();
        var view = window.GetVisualDescendants().OfType<RequestTabView>().Single(v => v.IsEffectivelyVisible);
        var grid = view.FindControl<Grid>("SplitGrid")!;
        var pane = view.FindControl<Control>("ResponsePane")!;
        var tab = Assert.IsType<RequestTabViewModel>(view.DataContext);
        var layout = settings.Current.Layout;
        try
        {
            tab.Response.Pane.SetLayoutCommand.Execute(ResponseLayout.Vertical);
            UiTestHelpers.Pump();
            Assert.Equal(SplitterSize, grid.RowDefinitions[1].ActualHeight);
            Assert.Equal(new Thickness(0, 4, 0, 8), pane.Margin);

            tab.Response.Pane.SetLayoutCommand.Execute(ResponseLayout.Horizontal);
            UiTestHelpers.Pump();
            Assert.Equal(SplitterSize, grid.ColumnDefinitions[1].ActualWidth);
            Assert.Equal(new Thickness(4, 0, 0, 8), pane.Margin);

            tab.Response.Pane.SetLayoutCommand.Execute(ResponseLayout.Vertical);
            UiTestHelpers.Pump();
            Assert.Equal(new Thickness(0, 4, 0, 8), pane.Margin);
        }
        finally
        {
            tab.Response.Pane.SetLayoutCommand.Execute(layout);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_code_editor_pads_its_text()
    {
        var editor = new CodeEditor { Language = "json", Text = "{}" };
        var window = new Window { Content = editor, Width = 400, Height = 200 };
        window.Show();
        UiTestHelpers.Pump();
        var inner = Assert.IsType<TextEditor>(editor.Content);
        Assert.Equal(new Thickness(4, 4, 0, 4), inner.Padding);
        window.Close();
    }
}
