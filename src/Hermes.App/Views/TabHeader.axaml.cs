using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Hermes.App.ViewModels;

namespace Hermes.App.Views;

public partial class TabHeader : UserControl
{
    public TabHeader() => InitializeComponent();

    private TabViewModelBase? Tab => DataContext as TabViewModelBase;

    private MainWindowViewModel? Main => TopLevel.GetTopLevel(this)?.DataContext as MainWindowViewModel;

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Tab is not { } tab || Main is not { } main)
        {
            return;
        }

        main.Tabs.SelectTabCommand.Execute(tab);
        // Double-clicking a preview tab keeps it.
        if (e.ClickCount >= 2)
        {
            main.Tabs.KeepTabCommand.Execute(tab);
        }
    }

    private void OnKeep(object? sender, RoutedEventArgs e)
    {
        if (Tab is { } tab)
        {
            Main?.Tabs.KeepTabCommand.Execute(tab);
        }
    }

    private void OnTogglePin(object? sender, RoutedEventArgs e)
    {
        if (Tab is { } tab)
        {
            Main?.Tabs.TogglePinCommand.Execute(tab);
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        // Middle click closes, like browsers and Postman.
        if (e.InitialPressMouseButton == MouseButton.Middle && Tab is { } tab && Main is { } main)
        {
            _ = main.TabClosing.CloseTabCommand.ExecuteAsync(tab);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        if (Tab is { } tab && Main is { } main)
        {
            _ = main.TabClosing.CloseTabCommand.ExecuteAsync(tab);
        }

        e.Handled = true;
    }

    private void OnCloseOthers(object? sender, RoutedEventArgs e)
    {
        if (Tab is { } tab && Main is { } main)
        {
            _ = main.TabClosing.CloseOtherTabsCommand.ExecuteAsync(tab);
        }
    }

    private void OnCloseAll(object? sender, RoutedEventArgs e) => _ = Main?.TabClosing.CloseAllTabsCommand.ExecuteAsync(null);

    private void OnDuplicate(object? sender, RoutedEventArgs e)
    {
        if (Tab is { } tab)
        {
            Main?.TabHost.DuplicateTabCommand.Execute(tab);
        }
    }
}
