using CommunityToolkit.Mvvm.ComponentModel;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Requests;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

/// <summary>What the settings tabs of a collection and a folder share: description, authorization and headers.</summary>
public abstract partial class ContainerTabViewModel : EntityTabViewModel, IAuthEditorContext
{
    private readonly IRequestContainer _container;

    protected ContainerTabViewModel(TabServices services, ITabHost host, IRequestContainer container, Guid id, bool isFolder)
        : base(services, host)
    {
        _container = container;
        EntityId = id;
        // A collection has nothing above it to inherit from.
        Auth = services.CreateAuthEditor(allowInherit: isFolder, this);
        Auth.FailureActionRequested += OnAuthFailureActionRequested;
        Auth.Changed += UpdateDirty;
        HeadersEditor = new ContainerHeadersViewModel(services, host, id, isFolder);
        HeadersEditor.Headers.Changed += UpdateDirty;
    }

    public override Guid EntityId { get; }

    public AuthEditorViewModel Auth { get; }

    /// <summary>The Headers tab: the headers defined here and, for a folder, what it inherits.</summary>
    public ContainerHeadersViewModel HeadersEditor { get; }

    /// <summary>The variables in scope here (globals, the collection's and the active environment's), shown by the editors in the tab.</summary>
    [ObservableProperty] public partial VariableScope Scope { get; set; } = VariableScope.Empty;

    [ObservableProperty] public partial string Description { get; set; } = "";
    [ObservableProperty] public partial int SelectedSection { get; set; }

    /// <summary>The description as it is saved: null when there is none.</summary>
    protected string? SavedDescription => string.IsNullOrWhiteSpace(Description) ? null : Description;

    protected override string ModelName
    {
        get => _container.Name;
        set => _container.Name = value;
    }

    /// <summary>The variables, auth and headers in effect here; null once it was deleted.</summary>
    protected abstract RequestContext? CreateContext();

    protected abstract EffectiveAuth? ResolveInheritedAuth();

    protected abstract AuthChainSource ChainSource();

    protected abstract IEnumerable<CollectionNode> ContainedItems { get; }

    private VariableScope BuildScope() => CreateContext() is { } context ? RequestContextResolver.BuildScope(context) : VariableScope.Empty;

    // The auth editor asks for these when it needs them. Only a request can override the app-wide SSL setting.
    VariableScope IAuthEditorContext.BuildScope() => BuildScope();

    bool IAuthEditorContext.VerifySsl => Services.Settings.Current.VerifySsl;

    SslSettingSource IAuthEditorContext.SslSource => SslSettingSource.AppWide;

    EffectiveAuth? IAuthEditorContext.ResolveInheritedAuth() => ResolveInheritedAuth();

    AuthChainSource IAuthEditorContext.ChainSource() => ChainSource();

    IEnumerable<CollectionNode>? IAuthEditorContext.ContainedItems() => ContainedItems;

    /// <summary>Loads the tab for the first time. For the constructor of each tab, once its own fields are set.</summary>
    protected void Initialize()
    {
        Load();
        Scope = BuildScope();
        HeadersEditor.Refresh();
    }

    protected override void LoadFields()
    {
        Description = _container.Description ?? "";
        Auth.Load(_container.Auth);
        HeadersEditor.Headers.Load(_container.Headers);
    }

    protected override AppliedEdits ApplyEdits()
    {
        var (description, auth, headers) = (_container.Description, _container.Auth, _container.Headers);
        _container.Description = SavedDescription;
        _container.Auth = Auth.ToModel();
        _container.Headers = HeadersEditor.Headers.ToModels();
        return new AppliedEdits(() => (_container.Description, _container.Auth, _container.Headers) = (description, auth, headers));
    }

    protected override void OnSaved() => HeadersEditor.Refresh();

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

    public override void OnVariablesChanged()
    {
        Scope = BuildScope();
        Auth.RefreshInherited();
        HeadersEditor.Refresh();
    }

    public override void OnWorkspaceChanged()
    {
        OnVariablesChanged();
        FollowRename();
    }

    public override void Dispose() => Auth.Dispose();
}
