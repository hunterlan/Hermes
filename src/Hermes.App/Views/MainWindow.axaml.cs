using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Views;

public partial class MainWindow : Window
{
    private const double TabStripWheelStepPixels = 60;
    private readonly DispatcherTimer _sessionTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private MainWindowViewModel? _viewModel;
    private bool _quitConfirmed;
    private bool _confirmingQuit;
    private bool _draftLossAccepted;

    // Header density breakpoint (window width). The trailing group (environment button with a 200px name)
    // needs ~343px, and each side group must fit its third of the header grid ((width - 24) / 3), so the
    // environment name trims below 1060px. Labels and the search placeholder fit at the 900px minimum.
    // Checked by MainWindowHeaderLayoutTests; re-measure there if these groups change.
    private const double TightHeaderWidth = 1060;

    public MainWindow()
    {
        InitializeComponent();
        // Tunnel so shortcuts work even when a text editor has focus (AvaloniaEdit swallows Ctrl+Enter, Ctrl+S, ...).
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        // Tunnel: a bubbling KeyDown handler on the list never sees Enter.
        EnvironmentList.AddHandler(KeyDownEvent, OnEnvironmentListKeyDown, RoutingStrategies.Tunnel);
        // Tunnel: handled before the scroll viewer sees the wheel, so a horizontal swipe isn't scrolled twice.
        TabScroller.AddHandler(PointerWheelChangedEvent, OnTabStripPointerWheelChanged, RoutingStrategies.Tunnel);
        TabStripGrid.SizeChanged += (_, _) => UpdateTabScrollerMaxWidth();
        NewTabButton.SizeChanged += (_, _) => UpdateTabScrollerMaxWidth();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        _sessionTimer.Tick += (_, _) =>
        {
            if (!IsQuittingAfterBug && _viewModel is { } viewModel)
            {
                viewModel.Session.SaveCommand.Execute(null);
            }
        };
        Closed += (_, _) => _viewModel?.OnWindowClosed();
        Opened += OnOpened;
        Closing += OnClosing;
    }

    private ColumnDefinition SidebarColumn => BodyGrid.ColumnDefinitions[0];

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty)
        {
            UpdateHeaderDensity(Bounds.Width);
        }
    }

    private void UpdateHeaderDensity(double windowWidth) => Classes.Set("tight", windowWidth < TightHeaderWidth);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.Tabs.PropertyChanged -= OnTabsPropertyChanged;
            _viewModel.CommandPalette.PropertyChanged -= OnPaletteChanged;
        }
        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.Tabs.PropertyChanged += OnTabsPropertyChanged;
            _viewModel.CommandPalette.PropertyChanged += OnPaletteChanged;
            SidebarColumn.Width = new GridLength(_viewModel.Session.SidebarWidth);
        }
    }

    // ---- tab strip ----

    // The tabs may take only the space left beside the + button, so + follows the last tab until they overflow.
    private void UpdateTabScrollerMaxWidth()
    {
        var buttonSpace = NewTabButton.Bounds.Width + NewTabButton.Margin.Left + NewTabButton.Margin.Right;
        TabScroller.MaxWidth = Math.Max(0, TabStripGrid.Bounds.Width - buttonSpace);
    }

    // The strip scrolls sideways: a vertical wheel (or Shift+wheel, or a horizontal touchpad swipe) moves it.
    private void OnTabStripPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        var delta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
        if (delta == 0)
        {
            return;
        }

        var maxOffsetX = Math.Max(0, TabScroller.Extent.Width - TabScroller.Viewport.Width);
        var offsetX = Math.Clamp(TabScroller.Offset.X - delta * TabStripWheelStepPixels, 0, maxOffsetX);
        TabScroller.Offset = new Vector(offsetX, TabScroller.Offset.Y);
        e.Handled = true;
    }

    // A tab that was just added has no container or bounds until the strip is laid out, so lay it out first.
    private void ScrollActiveTabIntoView() => Dispatcher.UIThread.Post(() =>
    {
        if (_viewModel?.Tabs.ActiveTab is not { } activeTab)
        {
            return;
        }

        var index = _viewModel.Tabs.Items.IndexOf(activeTab);
        TabScroller.UpdateLayout();
        TabItems.ContainerFromIndex(index)?.BringIntoView();
    }, DispatcherPriority.Loaded);

    // ---- command palette ----

    private void OnPaletteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CommandPaletteViewModel.IsOpen) && _viewModel?.CommandPalette.IsOpen == true)
        {
            Dispatcher.UIThread.Post(() => PaletteBox.Focus());
        }
        else if (e.PropertyName == nameof(CommandPaletteViewModel.Selected) && _viewModel?.CommandPalette.Selected is { } selected)
        {
            PaletteList.ScrollIntoView(selected);
        }
    }

    private void OnPaletteKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel?.CommandPalette is not { } palette)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                palette.Move(1);
                break;
            case Key.Up:
                palette.Move(-1);
                break;
            case Key.Enter:
                palette.Run();
                break;
            case Key.Escape:
                palette.Close();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnPaletteItemTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control { DataContext: PaletteItem item })
        {
            _viewModel?.CommandPalette.Run(item);
        }
    }

    private void OnPaletteBackdropPressed(object? sender, PointerPressedEventArgs e) => _viewModel?.CommandPalette.Close();

    private void OnTabsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabsViewModel.ActiveTab))
        {
            ScrollActiveTabIntoView();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainWindowViewModel.IsSidebarVisible) || _viewModel is null)
        {
            return;
        }
        // The splitter sets a pixel width on the column, so hiding the pane must collapse the column too.
        if (_viewModel.IsSidebarVisible)
        {
            SidebarColumn.Width = new GridLength(_viewModel.Session.SidebarWidth);
        }
        else
        {
            _viewModel.Session.SidebarWidth = SidebarColumn.ActualWidth > 0 ? SidebarColumn.ActualWidth : _viewModel.Session.SidebarWidth;
            SidebarColumn.Width = new GridLength(0);
        }
    }

    // After a bug the app quits without prompts or a final session write; see UnexpectedErrorHandler.
    private static bool IsQuittingAfterBug => App.Services?.GetService<UnexpectedErrorHandler>()?.IsQuitting == true;

    private async void OnOpened(object? sender, EventArgs e)
    {
        try
        {
            _sessionTimer.Start();
            _viewModel?.OnWindowOpened();
            var workspace = App.Services?.GetService<WorkspaceService>();
            if (workspace?.LoadErrors.Count > 0)
            {
                await App.Services!.GetRequiredService<DialogService>().ShowLoadErrorsAsync(workspace);
            }
        }
        catch (Exception exception)
        {
            await ReportHandlerFailureAsync("Opening the window", exception);
        }
    }

    private static async Task ReportHandlerFailureAsync(string action, Exception exception)
    {
        if (App.Services?.GetService<DialogService>() is { } dialogs)
        {
            await dialogs.ReportUnexpectedErrorAsync(action, exception);
        }
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        try
        {
            await HandleClosingAsync(e);
        }
        catch (Exception exception)
        {
            await ReportHandlerFailureAsync("Closing the window", exception);
        }
    }

    private async Task HandleClosingAsync(WindowClosingEventArgs e)
    {
        if (_viewModel is null)
        {
            return;
        }

        if (IsQuittingAfterBug)
        {
            _sessionTimer.Stop();
            return;
        }
        // The OS won't wait for a prompt when it shuts down.
        if (_confirmingQuit)
        {
            // Closed again while the prompts are up: they decide.
            e.Cancel = true;
            return;
        }
        if (_viewModel.TabClosing.HasUnsavedEdits && !_quitConfirmed && e.CloseReason != WindowCloseReason.OSShutdown)
        {
            e.Cancel = true;
            _confirmingQuit = true;
            bool confirmed;
            try
            {
                confirmed = await _viewModel.TabClosing.ConfirmQuitAsync();
            }
            finally
            {
                _confirmingQuit = false;
            }
            if (!confirmed)
            {
                return;
            }

            _quitConfirmed = true;
            Close();
            return;
        }

        _sessionTimer.Stop();
        if (_viewModel.IsSidebarVisible && SidebarColumn.ActualWidth > 0)
        {
            _viewModel.Session.SidebarWidth = SidebarColumn.ActualWidth;
        }

        if (_viewModel.Session.SaveBeforeQuit() is not { } error || _draftLossAccepted
            || e.CloseReason == WindowCloseReason.OSShutdown)
        {
            return;
        }

        // Unsaved drafts live only in the session; without it they'd be lost without a word.
        e.Cancel = true;
        _confirmingQuit = true;
        bool quitAnyway;
        try
        {
            quitAnyway = await _viewModel.Session.ConfirmQuitLosingDraftsAsync(error);
        }
        finally
        {
            _confirmingQuit = false;
        }
        if (!quitAnyway)
        {
            // Hermes stays open, so the next close asks about unsaved tabs again.
            _quitConfirmed = false;
            _sessionTimer.Start();
            return;
        }
        _draftLossAccepted = true;
        Close();
    }

    // ---- environment picker ----

    private void OnEnvironmentPickerOpened(object? sender, EventArgs e)
    {
        EnvironmentChevron.RenderTransform = new RotateTransform(180);
        FocusActiveEnvironment();
    }

    private void OnEnvironmentPickerClosed(object? sender, EventArgs e) => EnvironmentChevron.RenderTransform = null;

    private void OnEnvironmentListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || EnvironmentList.SelectedItem is not EnvironmentOption option)
        {
            return;
        }

        ActivateEnvironment(option);
        e.Handled = true;
    }

    private void OnEnvironmentListTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control { DataContext: EnvironmentOption option })
        {
            ActivateEnvironment(option);
        }
    }

    // The picker stays open so the newly active environment's values are visible.
    private void ActivateEnvironment(EnvironmentOption option)
    {
        if (_viewModel is null)
        {
            return;
        }

        _viewModel.EnvironmentPicker.SelectedOption = option;
        // Switching rebuilds the options, which drops the list's selection and focus.
        FocusActiveEnvironment();
    }

    private void FocusActiveEnvironment() => Dispatcher.UIThread.Post(() =>
    {
        var active = _viewModel?.EnvironmentPicker.Options.FirstOrDefault(o => o.IsActive);
        EnvironmentList.SelectedItem = active;
        if (active is not null)
        {
            EnvironmentList.ContainerFromItem(active)?.Focus(NavigationMethod.Directional);
        }
    }, DispatcherPriority.Loaded);

    // ---- drop files anywhere to import ----

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Copy;
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (_viewModel is null || !e.DataTransfer.Contains(DataFormat.File))
        {
            return;
        }

        var files = (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
        if (files.Count > 0)
        {
            _ = _viewModel.OpenImportCommand.ExecuteAsync(files);
        }
    }

    // ---- shortcuts ----

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.F1)
        {
            vm.TabHost.OpenManualCommand.Execute(null);
            e.Handled = true;
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrl)
        {
            return;
        }

        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        switch (e.Key)
        {
            case Key.Enter:
                Run(vm.SendActiveCommand);
                break;
            case Key.S:
                Run(vm.SaveActiveCommand);
                break;
            case Key.T or Key.N when !shift:
                Run(vm.TabHost.NewRequestCommand);
                break;
            case Key.W:
                Run(vm.TabClosing.CloseTabCommand);
                break;
            case Key.O:
                Run(vm.OpenImportCommand);
                break;
            case Key.OemComma:
                Run(vm.OpenSettingsCommand);
                break;
            case Key.OemBackslash or Key.OemPipe:
                Run(vm.ToggleSidebarCommand);
                break;
            case Key.K:
                Run(vm.OpenCommandPaletteCommand);
                break;
            case Key.J:
                Run(vm.ToggleActiveResponseCommand);
                break;
            case Key.E:
                EnvironmentButton.Flyout?.ShowAt(EnvironmentButton);
                break;
            case Key.L:
                // Hidden views of other tabs stay alive, so pick the one on screen.
                this.GetVisualDescendants().OfType<RequestTabView>().FirstOrDefault(view => view.IsEffectivelyVisible)?.FocusUrl();
                break;
            case Key.Tab:
                Run(shift ? vm.Tabs.PreviousTabCommand : vm.Tabs.NextTabCommand);
                break;
            case Key.PageDown:
                Run(vm.Tabs.NextTabCommand);
                break;
            case Key.PageUp:
                Run(vm.Tabs.PreviousTabCommand);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    // Shortcuts follow the same rules as the buttons bound to the same commands.
    private static void Run(ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}
