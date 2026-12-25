using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;

namespace Hermes.App.ViewModels;

/// <summary>The open tabs and the active one, as the tab strip shows them. Tells the tabs what changed outside them.</summary>
public sealed partial class TabsViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settings;

    public TabsViewModel(WorkspaceService workspace, SettingsService settings)
    {
        _settings = settings;
        Items.CollectionChanged += OnItemsChanged;
        workspace.VariablesChanged += OnVariablesChanged;
        workspace.EnvironmentsChanged += OnEnvironmentsChanged;
        workspace.CollectionChanged += _ => OnWorkspaceChanged();
        workspace.CollectionsListChanged += OnWorkspaceChanged;
        settings.Changed += OnSettingsChanged;
    }

    public ObservableCollection<TabViewModelBase> Items { get; } = [];

    [ObservableProperty] public partial TabViewModelBase? ActiveTab { get; set; }

    public bool HasTabs => Items.Count > 0;

    /// <summary>False in single-tab mode (Settings → Tabs off), where opening an item replaces the current tab.</summary>
    public bool ShowTabs => _settings.Current.ShowTabs;

    /// <summary>With tabs turned off there's only ever one tab, so the strip is hidden.</summary>
    public bool IsTabStripVisible => ShowTabs;

    /// <summary>How many tab views stay alive for instant switching; clamped in case the settings file was edited by hand.</summary>
    public int TabViewPoolSize => Math.Clamp(_settings.Current.TabViewPoolSize, 1, SettingsDialogViewModel.MaxTabViewPoolSize);

    /// <summary>Makes the open tab of the entity the active one. False when it has none.</summary>
    public bool TryFocus(Guid entityId)
    {
        if (Items.FirstOrDefault(t => t.EntityId == entityId) is not { } open)
        {
            return false;
        }

        ActiveTab = open;
        return true;
    }

    /// <summary>
    /// Adds the tab and makes it the active one: in place of <paramref name="replaced"/>, or next to the active tab when
    /// that's null or no longer open (e.g. its entity was deleted while the user was asked about it).
    /// </summary>
    public void Show(TabViewModelBase tab, TabViewModelBase? replaced)
    {
        var replacedIndex = replaced is null ? -1 : Items.IndexOf(replaced);
        if (replacedIndex < 0)
        {
            Items.Insert(ActiveTab is null ? Items.Count : Items.IndexOf(ActiveTab) + 1, tab);
        }
        else
        {
            Items[replacedIndex] = tab;
            replaced!.Dispose();
        }

        ActiveTab = tab;
    }

    /// <summary>Removes a tab without prompting (e.g. its entity was deleted).</summary>
    public void RemoveTab(TabViewModelBase tab)
    {
        var index = Items.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        Items.RemoveAt(index);
        tab.Dispose();
        if (ActiveTab == tab)
        {
            ActiveTab = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        }
    }

    /// <summary>Removes the tabs of the given entities without prompting.</summary>
    public void RemoveTabsFor(IEnumerable<Guid> entityIds)
    {
        var ids = entityIds.ToHashSet();
        foreach (var tab in Items.Where(t => ids.Contains(t.EntityId)).ToList())
        {
            RemoveTab(tab);
        }
    }

    /// <summary>Tells the tabs that the active environment or any variables changed.</summary>
    public void OnVariablesChanged()
    {
        foreach (var tab in Items)
        {
            tab.OnVariablesChanged();
        }
    }

    /// <summary>Cancels what the open tabs still have running; called when the app exits.</summary>
    public void Dispose()
    {
        foreach (var tab in Items)
        {
            tab.Dispose();
        }
    }

    [RelayCommand]
    private void SelectTab(TabViewModelBase tab) => ActiveTab = tab;

    [RelayCommand]
    private void KeepTab(TabViewModelBase tab) => tab.IsPreview = false;

    [RelayCommand]
    private void TogglePin(TabViewModelBase tab)
    {
        tab.IsPinned = !tab.IsPinned;
        // Pinned tabs sit together at the start of the strip.
        var target = tab.IsPinned ? Items.Count(t => t.IsPinned && t != tab) : Items.Count(t => t.IsPinned);
        Items.Move(Items.IndexOf(tab), target);
    }

    [RelayCommand]
    private void NextTab() => CycleTab(1);

    [RelayCommand]
    private void PreviousTab() => CycleTab(-1);

    private void CycleTab(int delta)
    {
        if (Items.Count == 0)
        {
            return;
        }

        var index = ActiveTab is null ? 0 : Items.IndexOf(ActiveTab);
        ActiveTab = Items[(index + delta + Items.Count) % Items.Count];
    }

    partial void OnActiveTabChanged(TabViewModelBase? oldValue, TabViewModelBase? newValue)
    {
        oldValue?.IsActive = false;
        newValue?.IsActive = true;
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var tab in e.NewItems?.OfType<TabViewModelBase>() ?? [])
        {
            tab.PropertyChanged += OnTabPropertyChanged;
        }

        foreach (var tab in e.OldItems?.OfType<TabViewModelBase>() ?? [])
        {
            tab.PropertyChanged -= OnTabPropertyChanged;
        }

        OnPropertyChanged(nameof(HasTabs));
        UpdateTitlePrefixes();
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabViewModelBase.Title))
        {
            UpdateTitlePrefixes();
        }
    }

    /// <summary>Same-named tabs show their collection so they can be told apart.</summary>
    private void UpdateTitlePrefixes()
    {
        var duplicates = Items.GroupBy(t => t.Title).Where(g => g.Count() > 1).SelectMany(g => g).ToHashSet();
        foreach (var tab in Items)
        {
            tab.TitlePrefix = duplicates.Contains(tab) ? tab.CollectionName : null;
        }
    }

    private void OnEnvironmentsChanged()
    {
        foreach (var matrix in Items.OfType<EnvironmentMatrixTabViewModel>())
        {
            matrix.OnVariablesChanged();
        }
    }

    private void OnWorkspaceChanged()
    {
        foreach (var tab in Items)
        {
            tab.OnWorkspaceChanged();
        }

        UpdateTitlePrefixes();
    }

    private void OnSettingsChanged()
    {
        foreach (var tab in Items)
        {
            tab.OnSettingsChanged();
        }

        OnPropertyChanged(nameof(ShowTabs));
        OnPropertyChanged(nameof(IsTabStripVisible));
        OnPropertyChanged(nameof(TabViewPoolSize));
    }
}
