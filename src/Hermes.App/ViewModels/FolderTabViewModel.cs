using System.Text.Json;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Requests;
using Hermes.Core.Serialization;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

/// <summary>Folder settings: overview, authorization and headers.</summary>
public sealed class FolderTabViewModel : ContainerTabViewModel
{
    private readonly FolderModel _folder;

    public FolderTabViewModel(TabServices services, ITabHost host, FolderModel folder)
        : base(services, host, folder, folder.Id, isFolder: true)
    {
        _folder = folder;
        Initialize();
    }

    public override SessionTabKind Kind => SessionTabKind.Folder;
    public override string KindIconKey => "IconFolderOutline";
    public override string KindName => "Folder";

    public string Breadcrumb => Services.Workspace.Find(_folder.Id) is { } location
        ? string.Join(" / ", new[] { location.Collection.Name }.Concat(location.Ancestors.Select(a => a.Name)))
        : "";

    protected override string DefaultName => "New Folder";

    protected override IEnumerable<CollectionNode> ContainedItems => _folder.Items;

    protected override RequestContext? CreateContext() =>
        Services.Workspace.Find(_folder.Id) is { } location
            ? Services.Workspace.CreateContextForContainer(location.Collection, _folder)
            : null;

    protected override EffectiveAuth? ResolveInheritedAuth() =>
        CreateContext() is { } context
            ? RequestContextResolver.ResolveAuth(context, AuthConfig.Inherit())
            : new EffectiveAuth(AuthConfig.NoAuth(), null);

    protected override AuthChainSource ChainSource() => new(AuthInheritance.OuterLevels(CreateContext()), "Folder", Name);

    protected override string Snapshot() => JsonSerializer.Serialize(new FolderModel
    {
        Id = _folder.Id,
        Description = Description,
        Auth = Auth.ToModel(),
        Headers = HeadersEditor.Headers.ToModels(),
    }, HermesJsonContext.Default.FolderModel);

    public override Task<bool> SaveAsync()
    {
        if (Services.Workspace.Find(_folder.Id) is not null)
        {
            return base.SaveAsync();
        }

        // The folder was deleted, so there is nothing left to save.
        IsDirty = false;
        return Task.FromResult(true);
    }

    protected override Task<StorageError?> TryWriteAsync() =>
        Services.Workspace.Find(_folder.Id) is { } location
            ? Services.Workspace.TrySaveCollectionAsync(location.Collection)
            : Task.FromResult<StorageError?>(null);

    public override void OnWorkspaceChanged()
    {
        base.OnWorkspaceChanged();
        OnPropertyChanged(nameof(Breadcrumb));
    }
}
