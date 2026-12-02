namespace Hermes.App.ViewModels.Sidebar;

/// <summary>The "Today", "Yesterday" or "MMMM d" heading above the entries of one local day.</summary>
public sealed class HistoryDayHeaderViewModel(DateTime day, string title) : HistoryRowViewModel
{
    public DateTime Day { get; } = day;
    public string Title { get; } = title;
}
