using Hermes.Core.Models;
using Hermes.Core.Serialization;

namespace Hermes.App.ViewModels;

/// <summary>Creates the tabs: for items of the workspace, for unsaved requests and from a saved session.</summary>
public sealed class TabFactory(TabServices services, ITabHost host)
{
    public RequestTabViewModel CreateBlankRequest() => new(services, host, HttpRequestModel.CreateNew());

    /// <summary>A tab for a saved request. It edits a copy, so the workspace only changes when it's saved.</summary>
    public RequestTabViewModel CreateRequest(HttpRequestModel model) => new(services, host, ModelCloner.Clone(model));

    /// <summary>A tab for an unsaved request, compared against a blank one so it shows as modified.</summary>
    public RequestTabViewModel CreateDraft(HttpRequestModel model) =>
        new(services, host, model, ModelCloner.Serialize(HttpRequestModel.CreateNew()));

    public CollectionTabViewModel CreateCollection(CollectionModel collection) => new(services, host, collection);

    public FolderTabViewModel CreateFolder(FolderModel folder) => new(services, host, folder);

    public EnvironmentTabViewModel CreateEnvironment(EnvironmentModel environment) => new(services, host, environment);

    public EnvironmentMatrixTabViewModel CreateEnvironmentMatrix() => new(services, host);

    public HelpTabViewModel CreateHelp() => new(services, host);

    /// <summary>The tab as it was saved in the session; null when what it showed was deleted.</summary>
    public TabViewModelBase? Restore(SessionTab saved)
    {
        var tab = CreateFromSession(saved);
        if (tab is null)
        {
            return null;
        }

        tab.IsPinned = saved.IsPinned;
        (tab as RequestTabViewModel)?.RestoreSession(saved);
        return tab;
    }

    private TabViewModelBase? CreateFromSession(SessionTab saved)
    {
        var workspace = services.Workspace;
        var id = saved.EntityId ?? Guid.Empty;
        return saved.Kind switch
        {
            SessionTabKind.Request => CreateRequestFromSession(id, saved.RequestDraft),
            SessionTabKind.Collection => workspace.FindCollection(id) is { } collection ? CreateCollection(collection) : null,
            SessionTabKind.Folder => workspace.Find(id)?.Node is FolderModel folder ? CreateFolder(folder) : null,
            SessionTabKind.Environment => workspace.FindEnvironment(id) is { } environment ? CreateEnvironment(environment) : null,
            SessionTabKind.EnvironmentMatrix => CreateEnvironmentMatrix(),
            SessionTabKind.Help => CreateHelp(),
            _ => null,
        };
    }

    private RequestTabViewModel? CreateRequestFromSession(Guid id, HttpRequestModel? draft)
    {
        if (services.Workspace.Find(id)?.Node is HttpRequestModel persisted)
        {
            // Load the draft (if any) but compare against what's saved, so the tab shows as modified.
            return draft is null ? CreateRequest(persisted) : new RequestTabViewModel(services, host, draft, SnapshotOf(persisted));
        }

        return draft is null ? null : new RequestTabViewModel(services, host, draft, BlankSnapshotFor(draft));
    }

    /// <summary>
    /// The snapshot of a blank request that has <paramref name="draft"/>'s Id, so an untouched blank tab comes back
    /// clean while an edited one stays modified. A blank request with a fresh Id would never match its draft.
    /// </summary>
    private string BlankSnapshotFor(HttpRequestModel draft)
    {
        var blank = HttpRequestModel.CreateNew();
        blank.Id = draft.Id;
        return SnapshotOf(blank);
    }

    /// <summary>The snapshot a clean tab would have for <paramref name="model"/> (normalised through the view model).</summary>
    private string SnapshotOf(HttpRequestModel model)
    {
        using var throwaway = CreateRequest(model);
        return ModelCloner.SerializeContent(throwaway.BuildModel());
    }
}
