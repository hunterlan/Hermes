using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.Core.Models;
using Hermes.Core.Serialization;

namespace Hermes.App.ViewModels.Sidebar;

public sealed partial class HistoryPaneViewModel : ObservableObject
{
    private readonly WorkspaceService _workspace;
    private readonly DialogService _dialogs;
    private readonly ITabHost _host;

    public HistoryPaneViewModel(WorkspaceService workspace, DialogService dialogs, ITabHost host)
    {
        _workspace = workspace;
        _dialogs = dialogs;
        _host = host;
        workspace.History.CollectionChanged += OnHistoryChanged;
        UpdateRows();
    }

    public ObservableCollection<HistoryRowViewModel> Rows { get; } = [];

    [ObservableProperty] public partial string Filter { get; set; } = "";

    public bool IsEmpty => Rows.Count == 0;

    partial void OnFilterChanged(string value) => UpdateRows();

    private void OnHistoryChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateRows();

    /// <summary>
    /// Brings <see cref="Rows"/> in line with the history and the filter: rows that are no longer wanted are
    /// removed and new ones inserted where they belong, while rows that stay keep their view model and aren't
    /// recreated. Headers and entries are newest first, grouped by local day.
    /// </summary>
    private void UpdateRows()
    {
        var wantedRows = BuildWantedRows();
        var wantedSet = new HashSet<HistoryRowViewModel>(wantedRows);
        for (var index = Rows.Count - 1; index >= 0; index--)
        {
            if (!wantedSet.Contains(Rows[index]))
            {
                Rows.RemoveAt(index);
            }
        }
        for (var index = 0; index < wantedRows.Count; index++)
        {
            var wanted = wantedRows[index];
            if (index < Rows.Count && ReferenceEquals(Rows[index], wanted))
            {
                continue;
            }

            var currentIndex = Rows.IndexOf(wanted);
            if (currentIndex < 0)
            {
                Rows.Insert(index, wanted);
            }
            else
            {
                Rows.Move(currentIndex, index);
            }
        }
        OnPropertyChanged(nameof(IsEmpty));
    }

    private List<HistoryRowViewModel> BuildWantedRows()
    {
        var existingItems = new Dictionary<HistoryEntry, HistoryItemViewModel>();
        var existingHeaders = new Dictionary<DateTime, HistoryDayHeaderViewModel>();
        foreach (var row in Rows)
        {
            if (row is HistoryItemViewModel item)
            {
                existingItems[item.Entry] = item;
            }
            else if (row is HistoryDayHeaderViewModel header)
            {
                existingHeaders[header.Day] = header;
            }
        }

        var filter = Filter.Trim();
        var today = DateTime.Today;
        var matchingEntries = _workspace.History
            .Where(entry => filter.Length == 0
                            || entry.Request.Url.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
                            || entry.Request.Method.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(entry => entry.Timestamp);

        var wantedRows = new List<HistoryRowViewModel>();
        DateTime? currentDay = null;
        foreach (var entry in matchingEntries)
        {
            var day = entry.Timestamp.LocalDateTime.Date;
            if (day != currentDay)
            {
                currentDay = day;
                var title = DayTitle(day, today);
                // A header whose title went stale (Today after midnight) is replaced, as a rebuild would.
                if (!existingHeaders.TryGetValue(day, out var header) || header.Title != title)
                {
                    header = new HistoryDayHeaderViewModel(day, title);
                }

                wantedRows.Add(header);
            }
            if (!existingItems.TryGetValue(entry, out var itemViewModel))
            {
                itemViewModel = new HistoryItemViewModel(entry);
            }

            wantedRows.Add(itemViewModel);
        }
        return wantedRows;
    }

    private static string DayTitle(DateTime day, DateTime today) =>
        day == today ? "Today"
        : day == today.AddDays(-1) ? "Yesterday"
        : day.ToString("MMMM d", CultureInfo.CurrentCulture);

    /// <summary>"Open in new tab" is hidden in single-tab mode, where every open replaces the current tab.</summary>
    public bool IsOpenInTabAvailable => _host.ShowTabs;

    /// <summary>Called when Settings → Tabs changed.</summary>
    public void OnShowTabsChanged() => OnPropertyChanged(nameof(IsOpenInTabAvailable));

    [RelayCommand]
    private async Task Open(HistoryItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        var copy = ModelCloner.Clone(item.Entry.Request);
        copy.Id = Guid.NewGuid();
        copy.Name = string.IsNullOrWhiteSpace(copy.Url) ? "Untitled Request" : copy.Url;
        await _host.OpenHistoryDraftAsync(copy);
    }

    [RelayCommand]
    private void Delete(HistoryItemViewModel? item)
    {
        if (item is not null)
        {
            _workspace.DeleteHistory(item.Entry);
        }
    }

    [RelayCommand]
    private async Task ClearAll()
    {
        if (_workspace.History.Count == 0)
        {
            return;
        }

        if (await _dialogs.ConfirmAsync("Clear history?", "All history entries will be permanently deleted.", "Clear all"))
        {
            _workspace.ClearHistory();
        }
    }
}
