using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Hermes.App.Services;
using Hermes.App.ViewModels.Sidebar;
using Hermes.App.Views.Sidebar;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

public class HistoryPaneTests
{
    private const int ManyEntries = 400;
    private const int WindowHeight = 600;
    private const int ListWidth = 320;

    [AvaloniaFact]
    public void An_empty_history_is_empty_and_the_first_entry_fills_it()
    {
        using var temp = new TempWorkspace();
        var pane = CreatePane(temp);
        Assert.True(pane.IsEmpty);

        temp.Workspace.AddHistory(EntryOn(0, "https://example.com/a"));

        Assert.False(pane.IsEmpty);
        Assert.Equal(2, pane.Rows.Count);
    }

    [AvaloniaFact]
    public void Entries_are_grouped_by_local_day_newest_first()
    {
        using var temp = new TempWorkspace();
        temp.Workspace.History.Add(EntryOn(1, "https://example.com/yesterday", hour: 9));
        temp.Workspace.History.Add(EntryOn(0, "https://example.com/morning", hour: 8));
        temp.Workspace.History.Add(EntryOn(3, "https://example.com/older"));
        temp.Workspace.History.Add(EntryOn(0, "https://example.com/evening", hour: 20));
        var pane = CreatePane(temp);

        Assert.Equal(
            [
                "Today", "https://example.com/evening", "https://example.com/morning",
                "Yesterday", "https://example.com/yesterday",
                DateTime.Today.AddDays(-3).ToString("MMMM d"), "https://example.com/older",
            ],
            Describe(pane));
    }

    [AvaloniaFact]
    public void A_new_entry_inserts_one_row_and_keeps_the_others()
    {
        using var temp = new TempWorkspace();
        temp.Workspace.History.Add(EntryOn(0, "https://example.com/first", hour: 8));
        temp.Workspace.History.Add(EntryOn(1, "https://example.com/second"));
        var pane = CreatePane(temp);
        var before = pane.Rows.ToList();
        var changes = RecordChanges(pane);

        temp.Workspace.AddHistory(EntryOn(0, "https://example.com/newest", hour: 20));

        Assert.Equal(["Today", "https://example.com/newest", "https://example.com/first",
            "Yesterday", "https://example.com/second"], Describe(pane));
        Assert.Single(changes);
        Assert.All(before, row => Assert.Contains(row, pane.Rows));
    }

    [AvaloniaFact]
    public void An_entry_on_a_new_day_adds_its_header_too()
    {
        using var temp = new TempWorkspace();
        temp.Workspace.History.Add(EntryOn(1, "https://example.com/yesterday"));
        var pane = CreatePane(temp);
        var changes = RecordChanges(pane);

        temp.Workspace.AddHistory(EntryOn(0, "https://example.com/today"));

        Assert.Equal(["Today", "https://example.com/today", "Yesterday", "https://example.com/yesterday"], Describe(pane));
        Assert.Equal(2, changes.Count);
    }

    [AvaloniaFact]
    public void Deleting_the_last_entry_of_a_day_removes_its_header()
    {
        using var temp = new TempWorkspace();
        var today = EntryOn(0, "https://example.com/today");
        temp.Workspace.History.Add(today);
        temp.Workspace.History.Add(EntryOn(1, "https://example.com/yesterday"));
        var pane = CreatePane(temp);
        var yesterdayRows = pane.Rows.Skip(2).ToList();

        temp.Workspace.DeleteHistory(today);

        Assert.Equal(["Yesterday", "https://example.com/yesterday"], Describe(pane));
        Assert.Equal(yesterdayRows, pane.Rows);
    }

    [AvaloniaFact]
    public void Deleting_one_of_several_entries_of_a_day_keeps_its_header()
    {
        using var temp = new TempWorkspace();
        var later = EntryOn(0, "https://example.com/later", hour: 20);
        temp.Workspace.History.Add(later);
        temp.Workspace.History.Add(EntryOn(0, "https://example.com/earlier", hour: 8));
        var pane = CreatePane(temp);

        temp.Workspace.DeleteHistory(later);

        Assert.Equal(["Today", "https://example.com/earlier"], Describe(pane));
    }

    [AvaloniaFact]
    public void Clearing_the_history_empties_the_list()
    {
        using var temp = new TempWorkspace();
        temp.Workspace.History.Add(EntryOn(0, "https://example.com/a"));
        var pane = CreatePane(temp);

        temp.Workspace.ClearHistory();

        Assert.True(pane.IsEmpty);
        Assert.Empty(pane.Rows);
    }

    [AvaloniaFact]
    public void A_filter_change_keeps_the_rows_that_still_match()
    {
        using var temp = new TempWorkspace();
        temp.Workspace.History.Add(EntryOn(0, "https://example.com/users/1", hour: 20));
        temp.Workspace.History.Add(EntryOn(0, "https://example.com/orders/1", hour: 12));
        temp.Workspace.History.Add(EntryOn(1, "https://example.com/users/2"));
        var pane = CreatePane(temp);
        var all = pane.Rows.ToList();

        pane.Filter = "users";

        Assert.Equal(["Today", "https://example.com/users/1", "Yesterday", "https://example.com/users/2"], Describe(pane));
        Assert.Same(all[0], pane.Rows[0]);
        Assert.Same(all[1], pane.Rows[1]);
        Assert.Same(all[4], pane.Rows[3]);

        pane.Filter = "";

        Assert.Equal(all.Count, pane.Rows.Count);
        Assert.Same(all[0], pane.Rows[0]);
        Assert.Same(all[1], pane.Rows[1]);
        Assert.Same(all[4], pane.Rows[4]);
    }

    [AvaloniaFact]
    public void A_filter_without_matches_makes_the_list_empty_and_clearing_it_brings_the_rows_back()
    {
        using var temp = new TempWorkspace();
        temp.Workspace.History.Add(EntryOn(0, "https://example.com/a"));
        var pane = CreatePane(temp);

        pane.Filter = "nothing like it";
        Assert.True(pane.IsEmpty);

        pane.Filter = "  ";
        Assert.False(pane.IsEmpty);
    }

    [AvaloniaFact]
    public void Only_the_visible_rows_get_controls()
    {
        using var temp = new TempWorkspace();
        for (var index = 0; index < ManyEntries; index++)
        {
            temp.Workspace.History.Add(EntryOn(0, $"https://example.com/{index}", hour: 0, minute: index % 60));
        }

        var pane = CreatePane(temp);
        var window = new Window { Content = new HistoryPaneView { DataContext = pane }, Width = ListWidth, Height = WindowHeight };
        window.Show();
        UiTestHelpers.Pump();

        var list = window.GetVisualDescendants().OfType<ItemsControl>().Single(control => control.Name == "HistoryList");
        var realizedRows = window.GetVisualDescendants().OfType<Border>().Count(border => border.Classes.Contains("historyRow"));
        Assert.Equal(ManyEntries + 1, pane.Rows.Count);
        Assert.InRange(realizedRows, 1, ManyEntries / 4);
        Assert.IsType<VirtualizingStackPanel>(list.ItemsPanelRoot);
        Assert.InRange(list.ItemsPanelRoot!.Children.Count, 1, ManyEntries / 4);

        // A new entry while scrolled to the top realizes no more than a row's worth of extra controls.
        temp.Workspace.AddHistory(EntryOn(0, "https://example.com/new", hour: 23, minute: 59));
        UiTestHelpers.Pump();
        Assert.InRange(window.GetVisualDescendants().OfType<Border>().Count(border => border.Classes.Contains("historyRow")),
            1, ManyEntries / 4);
        window.Close();
    }

    private static HistoryPaneViewModel CreatePane(TempWorkspace temp) =>
        new(temp.Workspace, new DialogService(), new NullTabHost());

    private static List<string> RecordChanges(HistoryPaneViewModel pane)
    {
        var changes = new List<string>();
        pane.Rows.CollectionChanged += (_, e) => changes.Add(e.Action.ToString());
        return changes;
    }

    private static List<string> Describe(HistoryPaneViewModel pane) =>
        pane.Rows.Select(row => row switch
        {
            HistoryDayHeaderViewModel header => header.Title,
            HistoryItemViewModel item => item.Url,
            _ => throw new InvalidOperationException("Unknown row."),
        }).ToList();

    private static HistoryEntry EntryOn(int daysAgo, string url, int hour = 12, int minute = 0) => new()
    {
        Timestamp = new DateTimeOffset(DateTime.Today.AddDays(-daysAgo).AddHours(hour).AddMinutes(minute)),
        Request = new HttpRequestModel { Url = url },
    };
}
