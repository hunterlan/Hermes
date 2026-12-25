using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.App.Views;

namespace Hermes.App.Tests;

/// <summary>The response dims while a new request is in flight, through the loading style, not a converter.</summary>
public class LoadingOpacityTests
{
    private const double DimmedOpacity = 0.35;

    [AvaloniaFact]
    public void The_response_items_dim_while_loading_and_return_when_done()
    {
        var main = UiTestHelpers.ShowMainWindow();
        var response = Assert.IsType<RequestTabViewModel>(main.ViewModel.Tabs.ActiveTab).Response;
        var view = new ResponseView { DataContext = response };
        var host = new Window { Width = 900, Height = 300, Content = view };
        host.Show();
        UiTestHelpers.Pump();
        var items = new Control[]
        {
            view.FindControl<Control>("HeaderStatusTag")!,
            view.FindControl<Control>("SentWithEnvironment")!,
            view.FindControl<Control>("TimeText")!,
            view.FindControl<Control>("SizeText")!,
        };
        try
        {
            Assert.All(items, item => Assert.Equal(1, item.Opacity));

            response.IsLoading = true;
            UiTestHelpers.Pump();
            Assert.All(items, item => Assert.Equal(DimmedOpacity, item.Opacity));

            response.IsLoading = false;
            UiTestHelpers.Pump();
            Assert.All(items, item => Assert.Equal(1, item.Opacity));
        }
        finally
        {
            host.Close();
            main.Window.Close();
            UiTestHelpers.Pump();
        }
    }
}
