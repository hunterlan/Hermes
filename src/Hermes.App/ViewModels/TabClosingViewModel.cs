using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;

namespace Hermes.App.ViewModels;

/// <summary>
/// Closes tabs the way the user asks for it: a tab with unsaved changes asks to save them first. Tabs whose item was
/// deleted don't ask; <see cref="TabsViewModel.CloseTabsFor"/> closes those.
/// </summary>
public sealed partial class TabClosingViewModel(TabsViewModel tabs, DialogService dialogs) : ObservableObject
{
    /// <summary>Closes the tab, or the active one when it's null.</summary>
    [RelayCommand]
    public async Task CloseTab(TabViewModelBase? tab)
    {
        tab ??= tabs.ActiveTab;
        if (tab is not null)
        {
            await TryCloseAsync(tab);
        }
    }

    [RelayCommand]
    private Task CloseOtherTabs(TabViewModelBase tab) => TryCloseAllAsync(tabs.Items.Where(t => t != tab && !t.IsPinned));

    [RelayCommand]
    private Task CloseAllTabs() => TryCloseAllAsync(tabs.Items.Where(t => !t.IsPinned));

    /// <summary>
    /// Run before Tabs is turned off: once the user confirms, closes every tab but the active one, pinned or not,
    /// asking to save each with unsaved changes. False when the user cancelled; tabs closed by then stay closed.
    /// </summary>
    public async Task<bool> CloseTabsForTurningTabsOffAsync()
    {
        var closing = tabs.Items.Where(t => t != tabs.ActiveTab).ToList();
        if (closing.Count == 0)
        {
            return true;
        }

        var confirmed = await dialogs.ConfirmAsync("Turn off tabs?",
            $"{closing.Count} {(closing.Count == 1 ? "tab" : "tabs")} will be closed: every tab except the current one, " +
            "including pinned tabs. You'll be asked to save any with unsaved changes.",
            "Close tabs");
        return confirmed && await TryCloseAllAsync(closing);
    }

    /// <summary>Asks to save a dirty tab. False when the user cancelled or the save didn't happen.</summary>
    public async Task<bool> ConfirmDiscardAsync(TabViewModelBase tab)
    {
        if (!tab.IsDirty)
        {
            return true;
        }

        return await dialogs.AskSaveChangesAsync(tab.Title) switch
        {
            SaveChangesResult.Cancel => false,
            // Asks again when the user went on editing while the tab was being saved.
            SaveChangesResult.Save => await tab.SaveAsync() && await ConfirmDiscardAsync(tab),
            _ => true,
        };
    }

    /// <summary>Tabs whose edits quitting would lose: dirty, and the session can't keep a draft of them.</summary>
    private IEnumerable<TabViewModelBase> TabsLosingEditsOnQuit => tabs.Items.Where(t => t.IsDirty && !t.KeepsDraftInSession);

    public bool HasUnsavedEdits => TabsLosingEditsOnQuit.Any();

    /// <summary>Asks to save each tab that would lose edits on quitting. False when the user cancelled.</summary>
    public async Task<bool> ConfirmQuitAsync()
    {
        foreach (var tab in TabsLosingEditsOnQuit.ToList())
        {
            tabs.ActiveTab = tab;
            if (!await ConfirmDiscardAsync(tab))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Closes the tabs one by one. False when the user cancelled; the rest stay open then.</summary>
    private async Task<bool> TryCloseAllAsync(IEnumerable<TabViewModelBase> closing)
    {
        foreach (var tab in closing.ToList())
        {
            if (!await TryCloseAsync(tab))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Closes the tab after asking about unsaved changes. False when the user cancelled.</summary>
    private async Task<bool> TryCloseAsync(TabViewModelBase tab)
    {
        if (!await ConfirmDiscardAsync(tab))
        {
            return false;
        }

        tabs.RemoveTab(tab);
        return true;
    }
}
