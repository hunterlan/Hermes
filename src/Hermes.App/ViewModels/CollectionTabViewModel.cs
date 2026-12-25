using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Serialization;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

/// <summary>Collection settings: overview, authorization and variables.</summary>
public sealed partial class CollectionTabViewModel : TabViewModelBase, IAuthEditorContext
{
    private readonly CollectionModel _collection;
    private string _snapshot;
    private bool _loading;

    public CollectionTabViewModel(TabServices services, CollectionModel collection) : base(services)
    {
        _collection = collection;
        Auth = services.CreateAuthEditor(allowInherit: false, this);
        Auth.FailureActionRequested += OnAuthFailureActionRequested;
        Auth.Changed += UpdateDirty;
        Variables.Changed += UpdateDirty;
        HeadersEditor = new ContainerHeadersViewModel(services, collection.Id, isFolder: false);
        HeadersEditor.Headers.Changed += UpdateDirty;
        Load();
        _snapshot = Snapshot();
        Scope = BuildScope();
        HeadersEditor.Refresh();
    }

    public override void Dispose() => Auth.Dispose();

    public override SessionTabKind Kind => SessionTabKind.Collection;
    public override Guid EntityId => _collection.Id;
    public override string KindIconKey => "IconCollections";
    public override string KindName => "Collection";

    public AuthEditorViewModel Auth { get; }
    public VariableListViewModel Variables { get; } = new();

    /// <summary>The Headers tab: headers sent with every request in the collection.</summary>
    public ContainerHeadersViewModel HeadersEditor { get; }

    /// <summary>The variables in scope for this collection (globals, its own and the active environment's), shown by the editors in the tab.</summary>
    [ObservableProperty] public partial VariableScope Scope { get; set; } = VariableScope.Empty;

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Description { get; set; } = "";
    [ObservableProperty] public partial int SelectedSection { get; set; }

    public int RequestCount => Count(_collection.Items, f => f is HttpRequestModel);
    public int FolderCount => Count(_collection.Items, f => f is FolderModel);

    private static int Count(IEnumerable<CollectionNode> items, Func<CollectionNode, bool> predicate) =>
        items.Sum(i => (predicate(i) ? 1 : 0) + (i is FolderModel f ? Count(f.Items, predicate) : 0));

    private VariableScope BuildScope() => Services.Workspace.CreateContextForContainer(_collection, null).BuildScope();

    // The auth editor asks for these when it needs them. A collection has nothing above it, and no SSL override.
    VariableScope IAuthEditorContext.BuildScope() => BuildScope();

    bool IAuthEditorContext.VerifySsl => Services.Settings.Current.VerifySsl;

    SslSettingSource IAuthEditorContext.SslSource => SslSettingSource.AppWide;

    EffectiveAuth? IAuthEditorContext.ResolveInheritedAuth() => null;

    AuthChainSource IAuthEditorContext.ChainSource() => new([], "Collection", Name);

    IEnumerable<CollectionNode>? IAuthEditorContext.ContainedItems() => _collection.Items;

    private void Load()
    {
        _loading = true;
        Name = _collection.Name;
        Title = _collection.Name;
        Description = _collection.Description ?? "";
        Auth.Load(_collection.Auth);
        Variables.Load(_collection.Variables);
        HeadersEditor.Headers.Load(_collection.Headers);
        _loading = false;
    }

    private string Snapshot() => JsonSerializer.Serialize(new CollectionModel
    {
        Id = _collection.Id,
        Name = Name,
        Description = Description,
        Auth = Auth.ToModel(),
        Variables = Variables.ToModels(),
        Headers = HeadersEditor.Headers.ToModels(),
    }, HermesJsonContext.Default.CollectionModel);

    private void UpdateDirty()
    {
        if (!_loading)
        {
            IsDirty = Snapshot() != _snapshot;
        }
    }

    partial void OnNameChanged(string value)
    {
        Title = value;
        UpdateDirty();
    }

    partial void OnDescriptionChanged(string value) => UpdateDirty();

    protected override void OnActiveChanged(bool isActive)
    {
        if (isActive)
        {
            return;
        }

        HeadersEditor.HideRevealedValues();
        Auth.HideRevealedValues();
    }

    public override async Task<bool> SaveAsync()
    {
        var previous = (_collection.Name, _collection.Description, _collection.Auth, _collection.Variables, _collection.Headers);
        _collection.Name = string.IsNullOrWhiteSpace(Name) ? "New Collection" : Name.Trim();
        _collection.Description = string.IsNullOrWhiteSpace(Description) ? null : Description;
        _collection.Auth = Auth.ToModel();
        _collection.Variables = Variables.ToModels();
        _collection.Headers = HeadersEditor.Headers.ToModels();
        if (!await WriteWithRetryAsync(() => Services.Workspace.TrySaveCollectionAsync(_collection)))
        {
            // Not on disk, so not in the collection either; the edits stay in the tab.
            (_collection.Name, _collection.Description, _collection.Auth, _collection.Variables, _collection.Headers) = previous;
            return false;
        }
        Name = _collection.Name;
        _snapshot = Snapshot();
        UpdateDirty();
        HeadersEditor.Refresh();
        return true;
    }

    [RelayCommand]
    private Task Save() => SaveAsync();

    public override void OnVariablesChanged()
    {
        Scope = BuildScope();
        HeadersEditor.Refresh();
    }

    public override void OnWorkspaceChanged()
    {
        Scope = BuildScope();
        HeadersEditor.Refresh();
        OnPropertyChanged(nameof(RequestCount));
        OnPropertyChanged(nameof(FolderCount));
        // Renamed from the sidebar while the tab was clean: follow it.
        if (!IsDirty && Name != _collection.Name)
        {
            Load();
            _snapshot = Snapshot();
        }
    }
}
