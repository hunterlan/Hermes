using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Serialization;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

/// <summary>Folder settings: overview, authorization and headers.</summary>
public sealed partial class FolderTabViewModel : TabViewModelBase, IAuthEditorContext
{
    private readonly FolderModel _folder;
    private string _snapshot;
    private bool _loading;

    public FolderTabViewModel(TabServices services, FolderModel folder) : base(services)
    {
        _folder = folder;
        Auth = services.CreateAuthEditor(allowInherit: true, this);
        Auth.Changed += UpdateDirty;
        Auth.FailureActionRequested += OnAuthFailureActionRequested;
        HeadersEditor = new ContainerHeadersViewModel(services, folder.Id, isFolder: true);
        HeadersEditor.Headers.Changed += UpdateDirty;
        Load();
        _snapshot = Snapshot();
        Scope = BuildScope();
        HeadersEditor.Refresh();
    }

    public override void Dispose() => Auth.Dispose();

    public override SessionTabKind Kind => SessionTabKind.Folder;
    public override Guid EntityId => _folder.Id;
    public override string KindIconKey => "IconFolderOutline";
    public override string KindName => "Folder";

    public AuthEditorViewModel Auth { get; }

    /// <summary>The Headers tab: the folder's own headers and what it inherits.</summary>
    public ContainerHeadersViewModel HeadersEditor { get; }

    /// <summary>The variables in scope for this folder (globals, its collection's and the active environment's), shown by the editors in the tab.</summary>
    [ObservableProperty] public partial VariableScope Scope { get; set; } = VariableScope.Empty;

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Description { get; set; } = "";
    [ObservableProperty] public partial int SelectedSection { get; set; }

    public string Breadcrumb => Services.Workspace.Find(_folder.Id) is { } location
        ? string.Join(" / ", new[] { location.Collection.Name }.Concat(location.Ancestors.Select(a => a.Name)))
        : "";

    private Core.Requests.RequestContext? CreateContext() =>
        Services.Workspace.Find(_folder.Id) is { } location
            ? Services.Workspace.CreateContextForContainer(location.Collection, _folder)
            : null;

    private VariableScope BuildScope() => CreateContext()?.BuildScope() ?? VariableScope.Empty;

    // The auth editor asks for these when it needs them. A folder has no SSL override, so it uses the app-wide setting.
    VariableScope IAuthEditorContext.BuildScope() => BuildScope();

    bool IAuthEditorContext.VerifySsl => Services.Settings.Current.VerifySsl;

    SslSettingSource IAuthEditorContext.SslSource => SslSettingSource.AppWide;

    EffectiveAuth? IAuthEditorContext.ResolveInheritedAuth() =>
        CreateContext()?.ResolveAuth(AuthConfig.Inherit()) ?? new EffectiveAuth(AuthConfig.NoAuth(), null);

    AuthChainSource IAuthEditorContext.ChainSource() => new(AuthInheritance.OuterLevels(CreateContext()), "Folder", Name);

    IEnumerable<CollectionNode>? IAuthEditorContext.ContainedItems() => _folder.Items;

    private void Load()
    {
        _loading = true;
        Name = _folder.Name;
        Title = _folder.Name;
        Description = _folder.Description ?? "";
        Auth.Load(_folder.Auth);
        HeadersEditor.Headers.Load(_folder.Headers);
        _loading = false;
    }

    private string Snapshot() => JsonSerializer.Serialize(new FolderModel
    {
        Id = _folder.Id,
        Name = Name,
        Description = Description,
        Auth = Auth.ToModel(),
        Headers = HeadersEditor.Headers.ToModels(),
    }, HermesJsonContext.Default.FolderModel);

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
        if (Services.Workspace.Find(_folder.Id) is not { } location)
        {
            return true;
        }

        var previous = (_folder.Name, _folder.Description, _folder.Auth, _folder.Headers);
        _folder.Name = string.IsNullOrWhiteSpace(Name) ? "New Folder" : Name.Trim();
        _folder.Description = string.IsNullOrWhiteSpace(Description) ? null : Description;
        _folder.Auth = Auth.ToModel();
        _folder.Headers = HeadersEditor.Headers.ToModels();
        if (!await WriteWithRetryAsync(() => Services.Workspace.TrySaveCollectionAsync(location.Collection)))
        {
            // Not on disk, so not in the folder either; the edits stay in the tab.
            (_folder.Name, _folder.Description, _folder.Auth, _folder.Headers) = previous;
            return false;
        }
        Name = _folder.Name;
        _snapshot = Snapshot();
        UpdateDirty();
        HeadersEditor.Refresh();
        return true;
    }

    [RelayCommand]
    private Task Save() => SaveAsync();

    public override void OnWorkspaceChanged()
    {
        OnPropertyChanged(nameof(Breadcrumb));
        Scope = BuildScope();
        Auth.RefreshInherited();
        HeadersEditor.Refresh();
        if (!IsDirty && Name != _folder.Name)
        {
            Load();
            _snapshot = Snapshot();
        }
    }

    public override void OnVariablesChanged()
    {
        Scope = BuildScope();
        Auth.RefreshInherited();
        HeadersEditor.Refresh();
    }
}
