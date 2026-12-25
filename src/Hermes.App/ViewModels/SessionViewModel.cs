using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.Core.Models;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

/// <summary>Saves what is open in the window and brings it back at the next start.</summary>
public sealed partial class SessionViewModel(WorkspaceService workspace, DialogService dialogs, TabsViewModel tabs, TabHostViewModel tabHost)
{
    private const double MinSidebarWidth = 200;
    private const double MaxSidebarWidth = 600;

    /// <summary>The width the sidebar has while it is shown. The window sets it after a resize.</summary>
    public double SidebarWidth { get; set; } = new SessionState().SidebarWidth;

    /// <summary>Opens what the last session had open and selects its environment.</summary>
    public void Restore()
    {
        var session = workspace.LoadSession();
        if (session.ActiveEnvironmentId is { } environmentId && workspace.FindEnvironment(environmentId) is { } environment
            && environment != workspace.Globals)
        {
            workspace.ActiveEnvironment = environment;
        }

        SidebarWidth = Math.Clamp(session.SidebarWidth, MinSidebarWidth, MaxSidebarWidth);
        tabHost.Restore(session.Tabs, session.ActiveTabIndex);
    }

    /// <summary>
    /// Persists open tabs (including unsaved drafts), the active environment and layout. Only the snapshot is taken
    /// here; the file is written off the UI thread.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public Task SaveAsync() => workspace.SaveSessionAsync(Current());

    /// <summary>
    /// Saves the session as the app quits. Returns the error only when the write failed while a tab has unsaved edits
    /// kept as a draft in the session, so quitting would lose them; null otherwise.
    /// It waits for the write, and so for every write queued before it: the window is closing, also on an OS shutdown
    /// that won't wait for a second close, and the session has to be on disk before the process ends. The write never
    /// needs the UI thread, so waiting can't deadlock.
    /// </summary>
    public StorageError? SaveBeforeQuit() =>
        workspace.TrySaveSessionAsync(Current()).GetAwaiter().GetResult() is { } error
        && tabs.Items.Any(tab => tab.IsDirty && tab.KeepsDraftInSession)
            ? error
            : null;

    /// <summary>Asks whether to quit although unsaved drafts can't be kept. True to quit anyway.</summary>
    public Task<bool> ConfirmQuitLosingDraftsAsync(StorageError error) => dialogs.ConfirmQuitLosingDraftsAsync(error);

    private SessionState Current() => new()
    {
        Tabs = tabs.Items.Select(tab => tab.ToSession()).ToList(),
        ActiveTabIndex = tabs.ActiveTab is null ? 0 : tabs.Items.IndexOf(tabs.ActiveTab),
        ActiveEnvironmentId = workspace.ActiveEnvironment?.Id,
        SidebarWidth = SidebarWidth,
    };
}
