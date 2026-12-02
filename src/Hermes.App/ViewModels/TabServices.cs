using Hermes.App.Services;
using Hermes.Core.Auth;
using Hermes.Core.Http;

namespace Hermes.App.ViewModels;

/// <summary>Dependencies shared by all tabs.</summary>
public sealed class TabServices(
    WorkspaceService workspace,
    RequestSendService sender,
    RequestSaveService saver,
    OAuth2Service oauth,
    DialogService dialogs,
    SettingsService settings,
    HttpClientProvider http,
    ManualService manual,
    TimeProvider timeProvider)
{
    public WorkspaceService Workspace { get; } = workspace;
    public OAuth2Service OAuth { get; } = oauth;
    public DialogService Dialogs { get; } = dialogs;
    public SettingsService Settings { get; } = settings;
    public HttpClientProvider Http { get; } = http;
    public ManualService Manual { get; } = manual;
    public TimeProvider TimeProvider { get; } = timeProvider;
    public RequestSendService Sender { get; } = sender;
    public RequestSaveService Saver { get; } = saver;

    /// <summary>
    /// Opens (or focuses) the tab of the folder or collection with the given id. Set by the main window, which owns
    /// the tabs, so a tab can link to another without knowing about it; does nothing until then.
    /// </summary>
    public Func<Guid, Task>? OpenContainerAsync { get; set; }

    /// <summary>Opens the app's Settings dialog. Set by the main window, like <see cref="OpenContainerAsync"/>.</summary>
    public Func<Task>? OpenSettingsAsync { get; set; }

    /// <summary>The auth editor of a tab; <paramref name="context"/> is the tab itself, which supplies what the editor reads from it.</summary>
    public AuthEditorViewModel CreateAuthEditor(bool allowInherit, IAuthEditorContext context) =>
        new(OAuth, Dialogs.OpenUrlAsync, Dialogs.CopyTextAsync, context, allowInherit, TimeProvider);
}
