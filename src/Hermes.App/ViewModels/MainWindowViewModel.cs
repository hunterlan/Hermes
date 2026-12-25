using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.App.ViewModels.Sidebar;
using Hermes.Core.Models;
using Hermes.Core.Storage;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly TabServices _services;
    private readonly List<StorageError> _problemsBeforeWindowOpened = [];
    private bool _windowOpened;
    private bool _windowClosed;

    public MainWindowViewModel(TabServices services)
    {
        _services = services;
        Tabs = new TabsViewModel(services.Workspace, services.Settings);
        TabClosing = new TabClosingViewModel(Tabs, services.Dialogs);
        TabHost = new TabHostViewModel(services, Tabs, TabClosing);
        Session = new SessionViewModel(services.Workspace, services.Dialogs, Tabs, TabHost);
        Collections = new CollectionsPaneViewModel(services.Workspace, services.Dialogs, TabHost);
        Environments = new EnvironmentsPaneViewModel(services.Workspace, services.Dialogs, TabHost);
        History = new HistoryPaneViewModel(services.Workspace, services.Dialogs, TabHost);

        // After the tabs: they hear about changes first, so they are up to date when the picker refreshes.
        EnvironmentPicker = new EnvironmentPickerViewModel(services.Workspace, TabHost);

        Tabs.PropertyChanged += OnTabsPropertyChanged;
        services.Settings.Changed += () =>
        {
            Collections.OnShowTabsChanged();
            History.OnShowTabsChanged();
        };
        Workspace.Secrets.ProtectionLost += () => Dispatcher.UIThread.Post(() =>
        {
            OnPropertyChanged(nameof(AreSecretsUnprotected));
            OnPropertyChanged(nameof(SecretsWarning));
        });
        Workspace.StorageProblem += ReportStorageProblem;
        _services.Settings.StorageProblem += ReportStorageProblem;
        CommandPalette = new CommandPaletteViewModel(PaletteItems);

        Session.Restore();
    }

    public CommandPaletteViewModel CommandPalette { get; }

    /// <summary>
    /// Shows a storage problem, from any thread. Before the window is open it is kept and shown when it opens; once the
    /// window has closed there is no one left to read it, so it is dropped.
    /// </summary>
    public void ReportStorageProblem(StorageError error) => Dispatcher.UIThread.Post(() =>
    {
        if (_windowClosed)
        {
            return;
        }

        if (_windowOpened)
        {
            _ = Dialogs.ShowStorageErrorsAsync("Storage problem", [error]);
        }
        else
        {
            _problemsBeforeWindowOpened.Add(error);
        }
    });

    /// <summary>The main window is open: shows what was reported before.</summary>
    public void OnWindowOpened()
    {
        _windowOpened = true;
        if (_problemsBeforeWindowOpened.Count == 0)
        {
            return;
        }

        var problems = _problemsBeforeWindowOpened.ToList();
        _problemsBeforeWindowOpened.Clear();
        _ = Dialogs.ShowStorageErrorsAsync("Storage problem", problems);
    }

    /// <summary>The main window has closed: later problems are no longer shown.</summary>
    public void OnWindowClosed() => _windowClosed = true;

    [RelayCommand]
    private void OpenCommandPalette() => CommandPalette.Open();

    private IEnumerable<PaletteItem> PaletteItems()
    {
        foreach (var (request, path) in CommandPaletteViewModel.Requests(Workspace.Collections))
        {
            yield return new PaletteItem(request.Name, $"{path} · {request.Url}", request.Method, null, () => TabHost.OpenRequestCommand.Execute(request));
        }

        yield return new PaletteItem("New request", null, null, "Ctrl T", () => TabHost.NewRequestCommand.Execute(null));
        yield return new PaletteItem("Import…", "Postman collection or environment, cURL", null, "Ctrl O", () => _ = OpenImport());
        yield return new PaletteItem("Open environments matrix", null, null, null, () => TabHost.OpenEnvironmentMatrixCommand.Execute(null));
        foreach (var option in EnvironmentPicker.Options)
        {
            yield return new PaletteItem($"Use environment: {option.Name}", null, null, null, () => EnvironmentPicker.SelectedOption = option);
        }

        yield return new PaletteItem("Toggle sidebar", null, null, "Ctrl \\", () => IsSidebarVisible = !IsSidebarVisible);
        yield return new PaletteItem("Collapse / expand response", null, null, "Ctrl J", () => ToggleActiveResponseCommand.Execute(null));
        yield return new PaletteItem("Show collections", null, null, null, () => ShowPane(SidebarPane.Collections));
        yield return new PaletteItem("Show environments", null, null, null, () => ShowPane(SidebarPane.Environments));
        yield return new PaletteItem("Show history", null, null, null, () => ShowPane(SidebarPane.History));
        yield return new PaletteItem("Toggle light / dark theme", null, null, null, () => ToggleThemeCommand.Execute(null));
        yield return new PaletteItem("Manage cookies", null, null, null, () => _ = OpenCookies());
        yield return new PaletteItem("Settings", null, null, "Ctrl ,", () => _ = OpenSettings());
        yield return new PaletteItem("Open manual", null, null, "F1", () => TabHost.OpenManualCommand.Execute(null));
    }

    private WorkspaceService Workspace => _services.Workspace;
    private DialogService Dialogs => _services.Dialogs;

    public CollectionsPaneViewModel Collections { get; }
    public EnvironmentsPaneViewModel Environments { get; }
    public HistoryPaneViewModel History { get; }

    /// <summary>The open tabs.</summary>
    public TabsViewModel Tabs { get; }

    /// <summary>Closes tabs, asking about unsaved changes.</summary>
    public TabClosingViewModel TabClosing { get; }

    /// <summary>Opens items in tabs.</summary>
    public TabHostViewModel TabHost { get; }

    /// <summary>Chooses the environment to send with.</summary>
    public EnvironmentPickerViewModel EnvironmentPicker { get; }

    /// <summary>Saves and restores what is open.</summary>
    public SessionViewModel Session { get; }

    [ObservableProperty] public partial SidebarPane SelectedPane { get; set; }
    [ObservableProperty] public partial bool IsSidebarVisible { get; set; } = true;

    public bool IsCollectionsPane => SelectedPane == SidebarPane.Collections;
    public bool IsEnvironmentsPane => SelectedPane == SidebarPane.Environments;
    public bool IsHistoryPane => SelectedPane == SidebarPane.History;

    partial void OnSelectedPaneChanged(SidebarPane value)
    {
        OnPropertyChanged(nameof(IsCollectionsPane));
        OnPropertyChanged(nameof(IsEnvironmentsPane));
        OnPropertyChanged(nameof(IsHistoryPane));
    }

    [RelayCommand]
    private void ShowPane(SidebarPane pane)
    {
        SelectedPane = pane;
        IsSidebarVisible = true;
    }

    /// <summary>Folder holding the workspace's plain JSON files (shown in the status bar).</summary>
    public string DataDirectory => Workspace.DataDirectory;

    /// <summary>True when there's no usable keychain, so secrets are written to the data files as plain text.</summary>
    public bool AreSecretsUnprotected => !Workspace.Secrets.IsProtected;

    /// <summary>The short tooltip of the "Secrets aren't protected" banner.</summary>
    public string SecretsWarning => $"Secret values are stored as plain text in {DataDirectory}. Click for details.";

    [RelayCommand]
    private async Task ShowSecretsProblem()
    {
        if (Workspace.Secrets.UnprotectedProblem is not { } problem)
        {
            return;
        }

        var facts = $"Secret values are stored as plain text in {DataDirectory}.";
        await Dialogs.ShowStorageErrorsAsync("Secrets aren't protected", [problem with { Summary = $"{facts} {problem.Summary}" }]);
    }

    public string AppVersion { get; } = "Hermes " + (typeof(MainWindowViewModel).Assembly.GetName().Version?.ToString(2) ?? "");

    // ---- active tab ----

    private void OnTabsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabsViewModel.ActiveTab) && Tabs.ActiveTab is { } active and not EnvironmentTabViewModel)
        {
            Collections.Reveal(active.EntityId);
        }
    }

    [RelayCommand]
    private async Task SaveActive()
    {
        if (Tabs.ActiveTab is { } active)
        {
            await active.SaveAsync();
        }
    }

    /// <summary>Sends the active request, or cancels it while it's in flight.</summary>
    [RelayCommand]
    private void SendActive() => (Tabs.ActiveTab as RequestTabViewModel)?.Sending.SendOrCancel();

    /// <summary>Collapses or expands the active request's response pane, in either layout.</summary>
    [RelayCommand]
    private void ToggleActiveResponse()
    {
        if (Tabs.ActiveTab is RequestTabViewModel tab)
        {
            tab.Response.Pane.ToggleCollapsedCommand.Execute(null);
        }
    }

    // Concurrent runs allowed: the theme applies at once, and the button stays enabled while the setting is written.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ToggleTheme() => _services.Settings.ToggleThemeAsync();

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarVisible = !IsSidebarVisible;

    // ---- dialogs ----

    [RelayCommand]
    public async Task OpenImport(IReadOnlyList<string>? files = null)
    {
        var vm = new ImportDialogViewModel(Dialogs);
        if (files is not null)
        {
            vm.AddFiles(files);
        }

        var result = await Dialogs.ShowDialogAsync<Core.Import.ImportResult>(new Views.Dialogs.ImportDialog { DataContext = vm });
        if (result is not null)
        {
            await ApplyImportAsync(result);
        }
    }

    /// <summary>Adds imported collections/environments to the workspace and opens imported cURL requests.</summary>
    public async Task ApplyImportAsync(Core.Import.ImportResult result)
    {
        // Ones that can't be written are left out of the workspace and listed with the import's own errors.
        var errors = result.Errors.ToList();
        foreach (var collection in result.Collections)
        {
            if (await Workspace.TryAddCollectionAsync(collection) is { } error)
            {
                errors.Add(error);
            }
        }

        foreach (var environment in result.Environments)
        {
            if (await Workspace.TryAddEnvironmentAsync(environment) is { } error)
            {
                errors.Add(error);
            }
        }

        foreach (var request in result.Requests)
        {
            // With tabs off each draft replaces the last; cancelling a save prompt stops opening the rest.
            if (!await TabHost.OpenDraftAsync(request))
            {
                break;
            }
        }

        if (result.Collections.Count > 0)
        {
            SelectedPane = SidebarPane.Collections;
            IsSidebarVisible = true;
            if (Collections.Find(result.Collections[^1].Id) is { } node)
            {
                node.IsExpanded = true;
                Collections.SelectedNode = node;
            }
        }
        else if (result.Environments.Count > 0)
        {
            SelectedPane = SidebarPane.Environments;
            IsSidebarVisible = true;
        }

        if (errors.Count > 0)
        {
            await Dialogs.ShowStorageErrorsAsync("Some items couldn't be imported", errors);
        }
    }

    [RelayCommand]
    private Task OpenSettings() => TabHost.OpenSettingsAsync();

    [RelayCommand]
    private async Task RevealDataDirectory() => await Dialogs.RevealFolderAsync(DataDirectory);

    [RelayCommand]
    private async Task OpenCookies() =>
        await Dialogs.ShowDialogAsync<object>(new Views.Dialogs.CookieManagerDialog { DataContext = new CookieManagerViewModel(_services.Http) });

    /// <summary>Cancels what the open tabs still have running; called when the app exits.</summary>
    public void Dispose() => Tabs.Dispose();
}
