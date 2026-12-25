using System.Text.Json;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Requests;
using Hermes.Core.Serialization;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

/// <summary>Collection settings: overview, authorization, headers and variables.</summary>
public sealed class CollectionTabViewModel : ContainerTabViewModel
{
    private readonly CollectionModel _collection;

    public CollectionTabViewModel(TabServices services, ITabHost host, CollectionModel collection)
        : base(services, host, collection, collection.Id, isFolder: false)
    {
        _collection = collection;
        Variables.Changed += UpdateDirty;
        Initialize();
    }

    public override SessionTabKind Kind => SessionTabKind.Collection;
    public override string KindIconKey => "IconCollections";
    public override string KindName => "Collection";

    public VariableListViewModel Variables { get; } = new();

    public int RequestCount => Count(_collection.Items, f => f is HttpRequestModel);
    public int FolderCount => Count(_collection.Items, f => f is FolderModel);

    protected override string DefaultName => "New Collection";

    protected override IEnumerable<CollectionNode> ContainedItems => _collection.Items;

    private static int Count(IEnumerable<CollectionNode> items, Func<CollectionNode, bool> predicate) =>
        items.Sum(i => (predicate(i) ? 1 : 0) + (i is FolderModel f ? Count(f.Items, predicate) : 0));

    protected override RequestContext CreateContext() => Services.Workspace.CreateContextForContainer(_collection, null);

    protected override EffectiveAuth? ResolveInheritedAuth() => null;

    protected override AuthChainSource ChainSource() => new([], "Collection", Name);

    protected override void LoadFields()
    {
        base.LoadFields();
        Variables.Load(_collection.Variables);
    }

    protected override string Snapshot() => JsonSerializer.Serialize(new CollectionModel
    {
        Id = _collection.Id,
        Description = Description,
        Auth = Auth.ToModel(),
        Variables = Variables.ToModels(),
        Headers = HeadersEditor.Headers.ToModels(),
    }, HermesJsonContext.Default.CollectionModel);

    protected override AppliedEdits ApplyEdits()
    {
        var shared = base.ApplyEdits();
        var variables = _collection.Variables;
        _collection.Variables = Variables.ToModels();
        return new AppliedEdits(() =>
        {
            shared.Undo();
            _collection.Variables = variables;
        });
    }

    protected override Task<StorageError?> TryWriteAsync() => Services.Workspace.TrySaveCollectionAsync(_collection);

    public override void OnWorkspaceChanged()
    {
        base.OnWorkspaceChanged();
        OnPropertyChanged(nameof(RequestCount));
        OnPropertyChanged(nameof(FolderCount));
    }
}
