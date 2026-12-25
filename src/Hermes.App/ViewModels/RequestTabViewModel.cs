using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.App.Views.Dialogs;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Requests;
using Hermes.Core.Serialization;
using Hermes.Core.Storage;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

public sealed partial class RequestTabViewModel : TabViewModelBase, IRenamable, IRequestSource, IAuthEditorContext
{
    private readonly ChangeTracker _changes = new();
    private readonly EditDebouncer _editsSettling = new();

    // Started the first time the tab is shown; null until then.
    private Task? _savedResponsesLoad;
    private bool _isDisposed;

    // Preserved, not editable in the UI.
    private string? _description;
    private string? _eventsJson;

    public static IReadOnlyList<string> Methods { get; } = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];

    public RequestTabViewModel(TabServices services, HttpRequestModel model, string? savedSnapshot = null) : base(services)
    {
        RequestId = model.Id;
        UrlEditor = new RequestUrlEditorViewModel();
        UrlEditor.Changed += AfterEdit;
        UrlEditor.CurlPasted += OnCurlPasted;
        HeadersEditor = new RequestHeadersViewModel(BuildModel, CreateContext,
            id => Services.OpenContainerAsync?.Invoke(id) ?? Task.CompletedTask, services.Dialogs.CopyTextAsync);
        HeadersEditor.Headers.Changed += AfterEdit;
        // A skipped inherited header updates the header rows in place, keeping focus, so only the dirty check runs.
        HeadersEditor.Changed += UpdateDirty;
        Preview = new RequestPreviewViewModel(this, services, UrlEditor, HeadersEditor);
        Body = new RequestBodyViewModel(services.Dialogs);
        Body.Changed += AfterEdit;
        Settings = new RequestSettingsViewModel(services.Settings);
        Settings.Changed += AfterEdit;
        Sections = new ComposerSectionsViewModel(UrlEditor, Body, Settings);

        Auth = services.CreateAuthEditor(allowInherit: true, this);
        Auth.Changed += AfterEdit;

        // Saved responses are read once the tab is shown (LoadSavedResponsesAsync), not here: a tab made only for its
        // snapshot, or restored behind another, never touches the disk.
        Response = new ResponseViewModel(services.Dialogs, services.Settings);
        Sending = new RequestSendViewModel(this, services, Response);

        FailureActions = new RequestFailureActionRouter(UrlEditor, Body, Settings, Sections, Auth, services.Dialogs,
            Sending.SendCommand, OpenAppSettingsCommand);
        Auth.FailureActionRequested += FailureActions.OnFailureActionRequested;
        Response.FailureActionRequested += FailureActions.OnFailureActionRequested;

        _editsSettling.Settled += OnEditsSettled;
        Load(model);
        _changes.MarkSaved(savedSnapshot ?? CurrentSnapshot());
        UpdateDirty();
        Preview.RefreshLocation();
    }

    public Guid RequestId { get; private set; }
    public override Guid EntityId => RequestId;
    public override SessionTabKind Kind => SessionTabKind.Request;
    public override string? Method => SelectedMethod;

    public bool IsPersisted => Services.Workspace.Find(RequestId) is not null;

    public RequestUrlEditorViewModel UrlEditor { get; }
    public RequestHeadersViewModel HeadersEditor { get; }
    public RequestPreviewViewModel Preview { get; }
    public RequestBodyViewModel Body { get; }
    public RequestSettingsViewModel Settings { get; }
    public ComposerSectionsViewModel Sections { get; }
    public AuthEditorViewModel Auth { get; }
    public ResponseViewModel Response { get; }
    public RequestSendViewModel Sending { get; }
    public RequestFailureActionRouter FailureActions { get; }

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string SelectedMethod { get; set; } = "GET";
    [ObservableProperty] public partial bool IsRenaming { get; set; }

    // ---- load / build ----

    private void Load(HttpRequestModel model)
    {
        using (_changes.Loading())
        {
            RequestId = model.Id;
            Name = model.Name;
            Title = model.Name;
            SelectedMethod = model.Method;
            UrlEditor.Load(model.Url, model.QueryParams, model.PathVariables);
            HeadersEditor.Load(model.Headers, model.SkippedInheritedHeaders);
            Body.Load(model.Body);
            Auth.Load(model.Auth);
            Settings.Load(model.Settings);
            _description = model.Description;
            _eventsJson = model.EventsJson;
        }
        OnPropertyChanged(nameof(Method));
        Preview.Refresh();
    }

    public HttpRequestModel BuildModel()
    {
        return new HttpRequestModel
        {
            Id = RequestId,
            Name = Name,
            Description = _description,
            EventsJson = _eventsJson,
            Method = string.IsNullOrWhiteSpace(SelectedMethod) ? "GET" : SelectedMethod.Trim().ToUpperInvariant(),
            Url = UrlEditor.Url,
            QueryParams = UrlEditor.Params.ToModels(),
            PathVariables = UrlEditor.PathVariables.ToModels(),
            Headers = HeadersEditor.Headers.ToModels(),
            SkippedInheritedHeaders = [.. HeadersEditor.SkippedInheritedHeaders],
            Body = Body.ToModel(),
            Auth = Auth.ToModel(),
            Settings = Settings.ToModel(),
        };
    }

    private string CurrentSnapshot() => ModelCloner.SerializeContent(BuildModel());

    public RequestContext CreateContext() => Services.Workspace.CreateContext(RequestId);

    public async Task ConfirmUploadsAsync(IReadOnlyList<ImportedUpload> uploads)
    {
        Body.ConfirmUploads(uploads);
        // The saved request gets only the yes; the tab's other edits stay unsaved. A failed write is reported by the
        // workspace and doesn't hold up the send.
        if (Services.Workspace.Find(RequestId) is { Node: HttpRequestModel saved } location && saved.Body.ConfirmUploads(uploads))
        {
            await Services.Workspace.SaveCollectionAsync(location.Collection);
        }
    }

    // The auth editor asks for these when it needs them, so they are not set up in the constructor.
    VariableScope IAuthEditorContext.BuildScope() => CreateContext().BuildScope();

    bool IAuthEditorContext.VerifySsl => Settings.VerifySsl;

    SslSettingSource IAuthEditorContext.SslSource =>
        Settings.VerifySslOverride is null ? SslSettingSource.AppWide : SslSettingSource.Request;

    EffectiveAuth? IAuthEditorContext.ResolveInheritedAuth() => CreateContext().ResolveAuth(AuthConfig.Inherit());

    AuthChainSource IAuthEditorContext.ChainSource() => new(AuthInheritance.OuterLevels(CreateContext()), "Request", Name);

    IEnumerable<CollectionNode>? IAuthEditorContext.ContainedItems() => null;

    // ---- change tracking ----
    // Edits are what the URL, headers, body, settings and auth report through Changed, plus the name and the method.

    partial void OnNameChanged(string value)
    {
        Title = value;
        AfterEdit();
    }

    partial void OnSelectedMethodChanged(string value)
    {
        OnPropertyChanged(nameof(Method));
        Sections.Method = value;
        AfterEdit();
    }

    /// <summary>
    /// Runs after each edit. Both the preview and the dirty check read the whole request, so they wait until typing
    /// pauses (<see cref="OnEditsSettled"/>). A clean tab is checked at once, though: its first edit marks it unsaved
    /// straight away, so closing right after it still asks, and the session keeps the draft.
    /// </summary>
    private void AfterEdit()
    {
        if (_changes.IsLoading)
        {
            return;
        }

        if (!IsDirty)
        {
            UpdateDirty();
        }

        _editsSettling.Restart();
    }

    private void OnEditsSettled(object? sender, EventArgs e)
    {
        Preview.Refresh();
        UpdateDirty();
    }

    /// <summary>Updates the preview and the dirty state now for edits still waiting for typing to pause.</summary>
    public void ApplyPendingEdits() => _editsSettling.Flush();

    private void UpdateDirty()
    {
        if (!_changes.IsLoading)
        {
            IsDirty = _changes.IsDirty(CurrentSnapshot());
        }
    }

    /// <summary>
    /// Remembers <paramref name="snapshot"/> as the saved request. After a write it is the one taken before it, so an
    /// edit made in the meantime counts as unsaved.
    /// </summary>
    private void MarkSaved(string snapshot)
    {
        _changes.MarkSaved(snapshot);
        UpdateDirty();
    }

    /// <summary>A cURL command pasted into the URL bar replaces the request, like Postman; the tab keeps its identity.</summary>
    private void OnCurlPasted(object? sender, CurlPastedEventArgs args)
    {
        var imported = args.Request;
        imported.Id = RequestId;
        imported.Name = Name;
        // A cURL command says nothing about saving, so pasting one must not turn saving back on.
        imported.Settings.DontSaveResponses = Settings.DontSaveResponses;
        Load(imported);
        UpdateDirty();
    }

    // ---- variables / workspace ----

    public override void OnSettingsChanged() => Settings.OnAppSettingsChanged();

    public override void OnVariablesChanged()
    {
        Preview.RefreshVariables();
        Preview.Refresh();
        Auth.RefreshInherited();
    }

    public override void OnWorkspaceChanged()
    {
        Preview.RefreshLocation();
        Auth.RefreshInherited();
        Preview.Refresh();
    }

    // ---- commands ----

    /// <summary>Cancels the send and the token request in flight and frees the preview image.</summary>
    public override void Dispose()
    {
        _isDisposed = true;
        _editsSettling.Dispose();
        Sending.Dispose();
        Auth.Dispose();
        Response.Dispose();
    }

    /// <summary>
    /// Reads the responses saved with this request into <see cref="ResponseViewModel.Saved"/>, off the UI thread, and
    /// shows the latest unless the pane already shows something (a send started meanwhile). Runs once; later calls
    /// return the same task. A tab closed, or saved as another request, before the read finishes ignores its result.
    /// </summary>
    public Task LoadSavedResponsesAsync() => _savedResponsesLoad ??= LoadSavedResponsesOnceAsync();

    private async Task LoadSavedResponsesOnceAsync()
    {
        var requestId = RequestId;
        var listedBefore = Response.Saved.Items.Count;
        var saved = await Services.Workspace.LoadResponsesAsync(requestId);
        if (_isDisposed || RequestId != requestId)
        {
            return;
        }
        // A response sent and saved while the read ran was put in front of the list meanwhile; the read, queued
        // before its write, doesn't have it, so it stays in front.
        var savedMeanwhile = Response.Saved.Items.Take(Response.Saved.Items.Count - listedBefore).Select(item => item.Saved);
        Response.Saved.SetSaved([.. savedMeanwhile.Concat(saved).Take(WorkspaceRepository.MaxSavedResponses)]);
        if (Response.IsEmpty)
        {
            await Response.Saved.ShowNewestAsync();
        }
    }

    [RelayCommand]
    private Task LoadSavedResponses() => LoadSavedResponsesAsync();

    protected override void OnActiveChanged(bool isActive)
    {
        if (isActive)
        {
            LoadSavedResponsesCommand.Execute(null);
            return;
        }
        HeadersEditor.HideRevealedValues();
        Auth.HideRevealedValues();
        Response.Sent.HideRevealedValues();
    }

    public override async Task<bool> SaveAsync()
    {
        if (Services.Workspace.Find(RequestId) is { } location)
        {
            // When the write is given up, the edits stay in the tab.
            var edited = BuildModel();
            var snapshot = ModelCloner.SerializeContent(edited);
            if (!await Services.Saver.SaveExistingAsync(location, edited))
            {
                return false;
            }

            MarkSaved(snapshot);
            return true;
        }
        return await SaveAsNewAsync(keepId: true);
    }

    [RelayCommand]
    private Task Save() => SaveAsync();

    [RelayCommand]
    private Task SaveAs() => SaveAsNewAsync(keepId: false);

    private async Task<bool> SaveAsNewAsync(bool keepId)
    {
        var dialogVm = new SaveRequestDialogViewModel(Services.Workspace, Name);
        var target = await Services.Dialogs.ShowDialogAsync<SaveRequestTarget>(new SaveRequestDialog { DataContext = dialogVm });
        if (target is null)
        {
            return false;
        }

        var previousId = RequestId;
        var previousName = Name;
        if (!keepId)
        {
            RequestId = Guid.NewGuid();
        }

        Name = target.Name;
        var model = BuildModel();
        var snapshot = ModelCloner.SerializeContent(model);
        if (!await Services.Saver.SaveNewAsync(target, model))
        {
            // Not on disk, so the tab is still the unsaved request it was.
            RequestId = previousId;
            Name = previousName;
            return false;
        }

        MarkSaved(snapshot);
        Preview.RefreshLocation();
        Auth.RefreshInherited();
        return true;
    }

    [RelayCommand]
    private void StartRename() => IsRenaming = true;

    /// <summary>Ends the in-place rename. A null name cancels it and keeps the current one.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task CommitRename(string? newName)
    {
        IsRenaming = false;
        if (newName is not null)
        {
            Name = string.IsNullOrWhiteSpace(newName) ? "Untitled Request" : newName;
        }

        return Task.CompletedTask;
    }

    /// <summary>The request was renamed from the sidebar. A clean tab stays clean.</summary>
    public void ApplyExternalRename(string name)
    {
        // An edit reverted just before still counts as one until typing pauses.
        ApplyPendingEdits();
        var wasDirty = IsDirty;
        Name = name;
        if (!wasDirty)
        {
            MarkSaved(CurrentSnapshot());
        }
    }

    public override bool KeepsDraftInSession => true;

    public override SessionTab ToSession() => new()
    {
        Kind = SessionTabKind.Request,
        EntityId = RequestId,
        RequestDraft = IsDirty || !IsPersisted ? BuildModel() : null,
        IsPinned = IsPinned,
        IsResponseCollapsed = Response.Pane.IsResponseCollapsed,
        ResponseSplitRatio = Response.Pane.ResponseSplitRatio,
        SideBySideResponseSplitRatio = Response.Pane.SideBySideResponseSplitRatio,
    };

    /// <summary>Puts back what <see cref="ToSession"/> kept besides the request and the pin: the response pane.</summary>
    public void RestoreSession(SessionTab saved) => Response.Pane.RestorePane(
        saved.IsResponseCollapsed, saved.ResponseSplitRatio, saved.SideBySideResponseSplitRatio);

    public override string? CollectionName => Services.Workspace.Find(RequestId)?.Collection.Name;
}
