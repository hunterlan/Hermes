using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>A tab host that opens nothing, for testing a sidebar pane or a tab on its own.</summary>
internal sealed class NullTabHost : ITabHost
{
    public bool ShowTabs => true;
    public List<Guid> ClosedEntities { get; } = [];
    public List<RenamedRequest> RenamedRequests { get; } = [];
    public List<Guid> OpenedContainers { get; } = [];
    public int SettingsOpened { get; private set; }

    public Task OpenRequestAsync(HttpRequestModel model) => Task.CompletedTask;
    public Task PreviewRequestAsync(HttpRequestModel model) => Task.CompletedTask;
    public Task OpenCollectionAsync(CollectionModel collection) => Task.CompletedTask;
    public Task OpenFolderAsync(FolderModel folder) => Task.CompletedTask;
    public Task OpenContainerAsync(Guid id)
    {
        OpenedContainers.Add(id);
        return Task.CompletedTask;
    }

    public Task OpenEnvironmentAsync(EnvironmentModel environment) => Task.CompletedTask;
    public Task OpenEnvironmentMatrixAsync() => Task.CompletedTask;
    public Task OpenHistoryDraftAsync(HttpRequestModel model) => Task.CompletedTask;
    public Task OpenSettingsAsync()
    {
        SettingsOpened++;
        return Task.CompletedTask;
    }

    public void CloseTabsFor(IEnumerable<Guid> entityIds) => ClosedEntities.AddRange(entityIds);
    public void OnRequestRenamed(Guid requestId, string name) => RenamedRequests.Add(new RenamedRequest(requestId, name));
}
