using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.App.Views.Dialogs;
using Hermes.Core.Models;
using Hermes.Core.Serialization;

namespace Hermes.App.ViewModels;

/// <summary>Opens items in tabs, for the main window, the sidebar and the tabs themselves.</summary>
public sealed partial class TabHostViewModel : ObservableObject, ITabHost
{
    private readonly TabServices _services;
    private readonly TabsViewModel _tabs;
    private readonly TabClosingViewModel _closing;
    private readonly TabFactory _factory;

    /// <summary>The last History draft opened and its content then; with tabs off an untouched one is replaced without asking.</summary>
    private HistoryDraft? _historyDraft;

    private sealed record HistoryDraft(RequestTabViewModel Tab, string OpenedContent);

    /// <summary>Where a new tab goes: in place of <c>Replaced</c>, or next to the active tab when that's null.</summary>
    private sealed record TabPlace(TabViewModelBase? Replaced);

    public TabHostViewModel(TabServices services, TabsViewModel tabs, TabClosingViewModel closing)
    {
        _services = services;
        _tabs = tabs;
        _closing = closing;
        _factory = new TabFactory(services, this);
    }

    public bool ShowTabs => _tabs.ShowTabs;

    private WorkspaceService Workspace => _services.Workspace;

    [RelayCommand]
    public async Task NewRequest()
    {
        if (await FindPlaceAsync() is { } place)
        {
            _tabs.Show(_factory.CreateBlankRequest(), place.Replaced);
        }
    }

    [RelayCommand]
    public async Task OpenRequestAsync(HttpRequestModel model)
    {
        if (!_tabs.TryFocus(model.Id))
        {
            if (await FindPlaceAsync() is not { } place)
            {
                return;
            }

            _tabs.Show(_factory.CreateRequest(model), place.Replaced);
        }

        _tabs.ActiveTab?.IsPreview = false;
    }

    public async Task PreviewRequestAsync(HttpRequestModel model)
    {
        if (_tabs.TryFocus(model.Id))
        {
            return;
        }

        var previousPreview = _tabs.Items.FirstOrDefault(t => t is { IsPreview: true, IsDirty: false });
        var place = previousPreview is null ? await FindPlaceAsync() : new TabPlace(previousPreview);
        if (place is not null)
        {
            var preview = _factory.CreateRequest(model);
            preview.IsPreview = true;
            _tabs.Show(preview, place.Replaced);
        }
    }

    public async Task OpenCollectionAsync(CollectionModel collection)
    {
        if (!_tabs.TryFocus(collection.Id) && await FindPlaceAsync() is { } place)
        {
            _tabs.Show(_factory.CreateCollection(collection), place.Replaced);
        }
    }

    public async Task OpenFolderAsync(FolderModel folder)
    {
        if (!_tabs.TryFocus(folder.Id) && await FindPlaceAsync() is { } place)
        {
            _tabs.Show(_factory.CreateFolder(folder), place.Replaced);
        }
    }

    public Task OpenContainerAsync(Guid id)
    {
        if (Workspace.FindCollection(id) is { } collection)
        {
            return OpenCollectionAsync(collection);
        }

        return Workspace.Find(id)?.Node is FolderModel folder ? OpenFolderAsync(folder) : Task.CompletedTask;
    }

    public async Task OpenEnvironmentAsync(EnvironmentModel environment)
    {
        if (!_tabs.TryFocus(environment.Id) && await FindPlaceAsync() is { } place)
        {
            _tabs.Show(_factory.CreateEnvironment(environment), place.Replaced);
        }
    }

    [RelayCommand]
    public async Task OpenEnvironmentMatrixAsync()
    {
        if (!_tabs.TryFocus(EnvironmentMatrixTabViewModel.MatrixId) && await FindPlaceAsync() is { } place)
        {
            _tabs.Show(_factory.CreateEnvironmentMatrix(), place.Replaced);
        }
    }

    /// <summary>Opens the manual, at <paramref name="fileName"/> when given.</summary>
    [RelayCommand]
    public async Task OpenManualAsync(string? fileName = null)
    {
        if (!_tabs.TryFocus(HelpTabViewModel.HelpId))
        {
            if (await FindPlaceAsync() is not { } place)
            {
                return;
            }

            _tabs.Show(_factory.CreateHelp(), place.Replaced);
        }

        if (fileName is not null && _tabs.ActiveTab is HelpTabViewModel help)
        {
            help.Navigate(fileName);
        }
    }

    public async Task OpenHistoryDraftAsync(HttpRequestModel model)
    {
        if (await FindPlaceAsync() is { } place)
        {
            var draft = _factory.CreateDraft(model);
            _tabs.Show(draft, place.Replaced);
            _historyDraft = new HistoryDraft(draft, ContentOf(draft));
        }
    }

    /// <summary>Opens an unsaved request. False when the user cancelled.</summary>
    public async Task<bool> OpenDraftAsync(HttpRequestModel model)
    {
        if (await FindPlaceAsync() is not { } place)
        {
            return false;
        }

        _tabs.Show(_factory.CreateDraft(model), place.Replaced);
        return true;
    }

    [RelayCommand]
    private async Task DuplicateTab(TabViewModelBase tab)
    {
        if (tab is not RequestTabViewModel request)
        {
            return;
        }

        var copy = request.BuildModel();
        copy.Id = Guid.NewGuid();
        copy.Name += " Copy";
        await OpenDraftAsync(copy);
    }

    public async Task OpenSettingsAsync()
    {
        var settings = new SettingsDialogViewModel(_services.Settings, _services.Dialogs, _services.Http, Workspace.DataDirectory,
            _closing.CloseTabsForTurningTabsOffAsync);
        await _services.Dialogs.ShowDialogAsync<bool>(new SettingsDialog { DataContext = settings });
        if (settings.ManualRequested)
        {
            await OpenManualAsync();
        }

        _tabs.OnVariablesChanged();
    }

    /// <summary>
    /// Where the next tab goes: next to the active one or, with tabs off, in its place, pinned or not, once the user has
    /// saved or discarded its changes. Null when the user cancelled or the save didn't happen. Asked before the tab is
    /// created, so nothing is built for a cancelled open.
    /// </summary>
    private async Task<TabPlace?> FindPlaceAsync()
    {
        if (ShowTabs || _tabs.ActiveTab is not { } current)
        {
            return new TabPlace(Replaced: null);
        }

        return IsUntouchedHistoryDraft(current) || await _closing.ConfirmDiscardAsync(current) ? new TabPlace(current) : null;
    }

    /// <summary>
    /// A History draft the user hasn't edited shows as modified but holds nothing to lose (History still has it),
    /// so single-tab mode replaces it without asking.
    /// </summary>
    private bool IsUntouchedHistoryDraft(TabViewModelBase tab) =>
        _historyDraft is { } history && history.Tab == tab && ContentOf(history.Tab) == history.OpenedContent;

    private static string ContentOf(RequestTabViewModel tab) => ModelCloner.SerializeContent(tab.BuildModel());

    public void CloseTabsFor(IEnumerable<Guid> entityIds) => _tabs.RemoveTabsFor(entityIds);

    public void OnRequestRenamed(Guid requestId, string name)
    {
        if (_tabs.Items.OfType<RequestTabViewModel>().FirstOrDefault(t => t.RequestId == requestId) is { } tab)
        {
            tab.ApplyExternalRename(name);
        }
    }

    /// <summary>
    /// Opens the tabs of a saved session, or a blank request when none come back. With tabs turned off only the active
    /// tab does. Through the UI a Tabs-off session holds just that one tab: turning tabs off closes the others first,
    /// asking to save any unsaved ones.
    /// </summary>
    /// <param name="activeIndex">Counts the saved tabs, some of which may not come back (their entity was deleted).</param>
    public void Restore(IReadOnlyList<SessionTab> savedTabs, int activeIndex)
    {
        var restored = new List<TabViewModelBase>();
        TabViewModelBase? active = null;
        foreach (var (index, saved) in savedTabs.Index())
        {
            if (_factory.Restore(saved) is not { } tab)
            {
                continue;
            }

            restored.Add(tab);
            if (index <= activeIndex || active is null)
            {
                active = tab;
            }
        }

        foreach (var tab in restored)
        {
            if (ShowTabs || tab == active)
            {
                _tabs.Items.Add(tab);
            }
            else
            {
                tab.Dispose();
            }
        }

        if (active is null)
        {
            _tabs.Show(_factory.CreateBlankRequest(), replaced: null);
        }
        else
        {
            _tabs.ActiveTab = active;
        }
    }
}
