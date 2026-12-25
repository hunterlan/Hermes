using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Hermes.App.Controls;
using Hermes.App.ViewModels;
using Hermes.App.Views;

namespace Hermes.App.Tests;

/// <summary>The pool of tab views behind the tab strip (issue #28).</summary>
public class TabViewHostTests
{
    [AvaloniaFact]
    public void Switching_back_to_a_recent_tab_shows_its_own_view_again()
    {
        var (window, vm, host) = ShowWindow(poolSize: 3);
        var first = vm.Tabs.ActiveTab!;
        var firstView = ActiveView(host);
        vm.TabHost.NewRequestCommand.Execute(null);
        UiTestHelpers.Pump();
        var secondView = ActiveView(host);

        vm.Tabs.ActiveTab = first;
        UiTestHelpers.Pump();

        Assert.NotSame(firstView, secondView);
        Assert.Same(firstView, ActiveView(host));
        Assert.Same(first, firstView.DataContext);
        Assert.False(secondView.IsEffectivelyVisible);
        Close(window, vm);
    }

    [AvaloniaFact]
    public void A_full_pool_hands_the_least_recently_used_view_to_the_new_tab()
    {
        var (window, vm, host) = ShowWindow(poolSize: 2);
        var oldest = vm.Tabs.ActiveTab!;
        var oldestView = ActiveView(host);
        vm.TabHost.NewRequestCommand.Execute(null);
        UiTestHelpers.Pump();
        var recent = vm.Tabs.ActiveTab!;

        vm.TabHost.NewRequestCommand.Execute(null);
        UiTestHelpers.Pump();

        Assert.Equal(2, host.LiveViewCount);
        Assert.Equal(2, RequestViews(host).Count);
        Assert.Same(oldestView, ActiveView(host));
        Assert.Same(vm.Tabs.ActiveTab, oldestView.DataContext);
        Assert.NotSame(oldest, oldestView.DataContext);

        // The recent tab kept its view; the oldest one gets a view back when it's opened again.
        vm.Tabs.ActiveTab = recent;
        UiTestHelpers.Pump();
        Assert.Same(recent, ActiveView(host).DataContext);
        vm.Tabs.ActiveTab = oldest;
        UiTestHelpers.Pump();
        Assert.Same(oldest, ActiveView(host).DataContext);
        Assert.Equal(2, RequestViews(host).Count);
        Close(window, vm);
    }

    [AvaloniaFact]
    public void Closing_a_tab_drops_its_view()
    {
        var (window, vm, host) = ShowWindow(poolSize: 3);
        var closing = vm.Tabs.ActiveTab!;
        vm.TabHost.NewRequestCommand.Execute(null);
        UiTestHelpers.Pump();
        Assert.Equal(2, host.LiveViewCount);

        vm.Tabs.RemoveTab(closing);
        UiTestHelpers.Pump();

        Assert.Equal(1, host.LiveViewCount);
        Assert.DoesNotContain(RequestViews(host), view => ReferenceEquals(view.DataContext, closing));
        Close(window, vm);
    }

    [AvaloniaFact]
    public void Lowering_the_pool_size_drops_the_oldest_views()
    {
        var (window, vm, host) = ShowWindow(poolSize: 3);
        vm.TabHost.NewRequestCommand.Execute(null);
        vm.TabHost.NewRequestCommand.Execute(null);
        UiTestHelpers.Pump();
        Assert.Equal(3, host.LiveViewCount);

        host.MaxLiveViews = 1;
        UiTestHelpers.Pump();

        Assert.Equal(1, host.LiveViewCount);
        Assert.Same(vm.Tabs.ActiveTab, ActiveView(host).DataContext);
        Close(window, vm);
    }

    [AvaloniaFact]
    public void Ctrl_L_focuses_the_url_of_the_tab_on_screen()
    {
        var (window, vm, host) = ShowWindow(poolSize: 3);
        vm.TabHost.NewRequestCommand.Execute(null);
        UiTestHelpers.Pump();

        window.KeyPressQwerty(PhysicalKey.L, RawInputModifiers.Control);
        UiTestHelpers.Pump();

        var urlBox = ActiveView(host).FindControl<VariableTextBox>("UrlBox")!;
        Assert.True(urlBox.IsKeyboardFocusWithin);
        Close(window, vm);
    }

    [AvaloniaFact]
    public void Typing_after_a_switch_never_reaches_the_hidden_tab()
    {
        var (window, vm, host) = ShowWindow(poolSize: 3);
        var first = (RequestTabViewModel)vm.Tabs.ActiveTab!;
        ActiveView(host).FocusUrl();
        UiTestHelpers.Pump();
        window.KeyTextInput("a");
        UiTestHelpers.Pump();
        var firstUrl = first.UrlEditor.Url;
        Assert.EndsWith("a", firstUrl);

        vm.TabHost.NewRequestCommand.Execute(null);
        UiTestHelpers.Pump();
        window.KeyTextInput("b");
        UiTestHelpers.Pump();

        Assert.Equal(firstUrl, first.UrlEditor.Url);
        Assert.DoesNotContain(RequestViews(host).Where(view => !view.IsEffectivelyVisible),
            view => view.GetVisualDescendants().OfType<InputElement>().Any(element => element.IsFocused));
        Close(window, vm);
    }

    private sealed record ShownWindow(MainWindow Window, MainWindowViewModel ViewModel, TabViewHost Host);

    private static ShownWindow ShowWindow(int poolSize)
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var host = window.FindControl<TabViewHost>("TabViews")!;
        host.MaxLiveViews = poolSize;
        UiTestHelpers.Pump();
        return new ShownWindow(window, vm, host);
    }

    private static RequestTabView ActiveView(TabViewHost host) =>
        RequestViews(host).Single(view => view.IsEffectivelyVisible);

    private static List<RequestTabView> RequestViews(TabViewHost host) =>
        host.GetVisualDescendants().OfType<RequestTabView>().ToList();

    private static void Close(Window window, MainWindowViewModel vm)
    {
        foreach (var tab in vm.Tabs.Items.ToList())
        {
            vm.Tabs.RemoveTab(tab);
        }

        window.Close();
    }
}
