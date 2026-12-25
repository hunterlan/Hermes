using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Auth;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

/// <summary>
/// The OAuth 2.0 part of the Auth section: its fields, getting, cancelling and clearing a token, and its failure.
/// </summary>
public sealed partial class OAuth2EditorViewModel : ObservableObject, IDisposable
{
    private static readonly IReadOnlySet<string> EditedFields = EditedFieldAttribute.NamesOn(typeof(OAuth2EditorViewModel));

    private readonly OAuth2Service _oauth;
    private readonly BrowserOpener _openBrowser;
    private readonly TextCopier _copyText;
    private readonly IAuthEditorContext _context;
    private readonly TimeProvider _timeProvider;
    private bool _loading;
    private CancellationTokenSource? _tokenCts;
    private string? _refreshToken;
    private DateTimeOffset? _expiresAt;

    public OAuth2EditorViewModel(OAuth2Service oauth, BrowserOpener openBrowser, TextCopier copyText, IAuthEditorContext context,
        TimeProvider timeProvider)
    {
        _oauth = oauth;
        _openBrowser = openBrowser;
        _copyText = copyText;
        _context = context;
        _timeProvider = timeProvider;
        SelectedGrantType = GrantTypes[0];
        SelectedClientAuth = ClientAuthOptions[0];
    }

    /// <summary>Raised when the user edits a field or a token is received or cleared.</summary>
    public event Action? Changed;

    /// <summary>Raised for a next step this editor can't carry out: opening the request's settings or the app's.</summary>
    public event EventHandler<RequestFailureActionEventArgs>? FailureActionRequested;

    /// <summary>The view should put the cursor in this field, e.g. the callback URL when its port is taken.</summary>
    public event Action<AuthEditorField>? FocusRequested;

    public IReadOnlyList<Option<OAuth2GrantType>> GrantTypes { get; } =
    [
        new("Authorization Code", OAuth2GrantType.AuthorizationCode),
        new("Client Credentials", OAuth2GrantType.ClientCredentials),
        new("Password Credentials", OAuth2GrantType.Password),
    ];

    public IReadOnlyList<Option<OAuth2ClientAuthentication>> ClientAuthOptions { get; } =
    [
        new("Send as Basic Auth header", OAuth2ClientAuthentication.Header),
        new("Send client credentials in body", OAuth2ClientAuthentication.Body),
    ];

    [ObservableProperty, EditedField, NotifyPropertyChangedFor(nameof(IsAuthCodeGrant)), NotifyPropertyChangedFor(nameof(IsPasswordGrant))]
    public partial Option<OAuth2GrantType> SelectedGrantType { get; set; }

    [ObservableProperty, EditedField] public partial string OAuthAuthUrl { get; set; } = "";
    [ObservableProperty, EditedField] public partial string OAuthTokenUrl { get; set; } = "";
    [ObservableProperty, EditedField] public partial string OAuthClientId { get; set; } = "";
    [ObservableProperty, EditedField] public partial string OAuthClientSecret { get; set; } = "";
    [ObservableProperty, EditedField] public partial string OAuthScope { get; set; } = "";
    [ObservableProperty, EditedField] public partial string OAuthRedirectUri { get; set; } = "";
    [ObservableProperty, EditedField] public partial string OAuthState { get; set; } = "";
    [ObservableProperty, EditedField] public partial bool OAuthUsePkce { get; set; } = true;
    [ObservableProperty, EditedField] public partial string OAuthUsername { get; set; } = "";
    [ObservableProperty, EditedField] public partial string OAuthPassword { get; set; } = "";
    [ObservableProperty, EditedField] public partial Option<OAuth2ClientAuthentication> SelectedClientAuth { get; set; }
    [ObservableProperty, EditedField] public partial string OAuthHeaderPrefix { get; set; } = "Bearer";
    [ObservableProperty, EditedField] public partial string OAuthAccessToken { get; set; } = "";

    public SensitiveValueViewModel AccessTokenSecret { get; } = new("", isSensitive: false, copyText: null);

    [ObservableProperty] public partial string TokenStatus { get; set; } = "";

    /// <summary>The sign-in address, shown while waiting for authorization when no browser could be opened.</summary>
    [ObservableProperty] public partial string? AuthorizationUrl { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TokenButtonCommand))]
    public partial bool IsFetchingToken { get; set; }

    /// <summary>Why the last attempt to get a token failed; null while there is no failure to show.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FailureActionLabel))]
    public partial RequestFailureViewModel? Failure { get; set; }

    /// <summary>The label of the one next step the failure offers.</summary>
    public string FailureActionLabel => Failure?.Model.Actions.FirstOrDefault() switch
    {
        RequestFailureAction.Retry => "Try again",
        RequestFailureAction.EditUrl => "Edit token URL",
        RequestFailureAction.EditCallbackUrl => "Edit callback URL",
        RequestFailureAction.OpenRequestSettings => "Open request settings",
        RequestFailureAction.OpenAppSettings => "Open settings",
        _ => "",
    };

    public bool IsAuthCodeGrant => SelectedGrantType.Value == OAuth2GrantType.AuthorizationCode;
    public bool IsPasswordGrant => SelectedGrantType.Value == OAuth2GrantType.Password;

    /// <summary>An edit too: receiving or clearing a token changes the expiry that is saved with it.</summary>
    [EditedField]
    public string TokenExpiry => _expiresAt is { } expires
        ? expires < _timeProvider.GetUtcNow() ? "Token expired" : $"Expires {expires.LocalDateTime:g}"
        : "";

    /// <summary>What the token button does: fetch a token, or cancel the fetch in progress.</summary>
    public ICommand TokenButtonCommand => IsFetchingToken ? CancelTokenCommand : GetNewAccessTokenCommand;

    /// <summary>Asks the view to put the cursor in <paramref name="field"/>.</summary>
    public void RequestFocus(AuthEditorField field) => FocusRequested?.Invoke(field);

    /// <summary>A token failure belongs to the settings it came from, not to whatever is picked next.</summary>
    public void ClearFailure() => Failure = null;

    partial void OnSelectedGrantTypeChanged(Option<OAuth2GrantType> value) => ClearFailure();

    partial void OnOAuthAccessTokenChanged(string value)
    {
        AccessTokenSecret.Value = value;
        AccessTokenSecret.IsSensitive = !VariableResolver.IsOnlyVariables(value);
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName is { } name && EditedFields.Contains(name))
        {
            Changed?.Invoke();
        }
    }

    public void Load(OAuth2Auth auth)
    {
        _loading = true;
        SelectedGrantType = GrantTypes.First(g => g.Value == auth.GrantType);
        OAuthAuthUrl = auth.AuthUrl;
        OAuthTokenUrl = auth.AccessTokenUrl;
        OAuthClientId = auth.ClientId;
        OAuthClientSecret = auth.ClientSecret;
        OAuthScope = auth.Scope;
        OAuthRedirectUri = auth.RedirectUri;
        OAuthState = auth.State;
        OAuthUsePkce = auth.UsePkce;
        OAuthUsername = auth.Username;
        OAuthPassword = auth.Password;
        SelectedClientAuth = ClientAuthOptions.First(c => c.Value == auth.ClientAuthentication);
        OAuthHeaderPrefix = auth.HeaderPrefix;
        OAuthAccessToken = auth.AccessToken;
        _refreshToken = auth.RefreshToken;
        _expiresAt = auth.ExpiresAt;
        TokenStatus = "";
        Failure = null;
        _loading = false;
        OnPropertyChanged(nameof(TokenExpiry));
    }

    public OAuth2Auth ToModel() => new()
    {
        GrantType = SelectedGrantType.Value,
        AuthUrl = OAuthAuthUrl,
        AccessTokenUrl = OAuthTokenUrl,
        ClientId = OAuthClientId,
        ClientSecret = OAuthClientSecret,
        Scope = OAuthScope,
        RedirectUri = OAuthRedirectUri,
        State = OAuthState,
        UsePkce = OAuthUsePkce,
        Username = OAuthUsername,
        Password = OAuthPassword,
        ClientAuthentication = SelectedClientAuth.Value,
        HeaderPrefix = OAuthHeaderPrefix,
        AccessToken = OAuthAccessToken,
        RefreshToken = _refreshToken,
        ExpiresAt = _expiresAt,
    };

    /// <summary>Masks the access token again, for when the user leaves the tab.</summary>
    public void HideRevealedValues() => AccessTokenSecret.Hide();

    /// <summary>Cancels a token request in progress, which also stops the callback listener and frees its port.</summary>
    public void Dispose() => CancelToken();

    [RelayCommand]
    private void CancelToken() => _tokenCts?.Cancel();

    [RelayCommand]
    private async Task GetNewAccessToken()
    {
        IsFetchingToken = true;
        Failure = null;
        TokenStatus = IsAuthCodeGrant ? "Waiting for authorization in your browser…" : "Requesting token…";
        _tokenCts = new CancellationTokenSource();
        try
        {
            var result = await _oauth.GetTokenAsync(ToModel(), _context.BuildScope(), OpenBrowserAsync, _context.VerifySsl, _tokenCts.Token, _context.SslSource);
            if (result.IsSuccess)
            {
                _refreshToken = result.RefreshToken;
                _expiresAt = result.ExpiresAt;
                OAuthAccessToken = result.AccessToken!;
                TokenStatus = "Token received.";
                OnPropertyChanged(nameof(TokenExpiry));
            }
            else if (result.IsCancelled)
            {
                TokenStatus = "Cancelled.";
            }
            else
            {
                ShowFailure(result.Failure ?? OAuth2FailureDescriber.FromMessage("No token was received."));
            }
        }
        catch (Exception ex)
        {
            // A Hermes bug, or something nobody has met yet. Once logging exists (#92) this should be logged too.
            ShowFailure(OAuth2FailureDescriber.FromUnexpected(ex));
        }
        finally
        {
            IsFetchingToken = false;
            AuthorizationUrl = null;
            _tokenCts.Dispose();
            _tokenCts = null;
        }
    }

    private void ShowFailure(RequestFailure failure)
    {
        TokenStatus = "";
        Failure = new RequestFailureViewModel(failure, text => _copyText(text));
        // The one thing to change is the callback port, so the cursor goes there.
        if (failure.Kind == RequestFailureKind.CallbackPortInUse)
        {
            FocusRequested?.Invoke(AuthEditorField.CallbackUrl);
        }
    }

    [RelayCommand]
    private async Task RunFailureAction()
    {
        if (Failure is not { } failure)
        {
            return;
        }

        var action = failure.Model.Actions.FirstOrDefault();
        switch (action)
        {
            case RequestFailureAction.Retry:
                await GetNewAccessTokenCommand.ExecuteAsync(null);
                break;
            case RequestFailureAction.EditUrl:
                FocusRequested?.Invoke(AuthEditorField.AccessTokenUrl);
                break;
            case RequestFailureAction.EditCallbackUrl:
                FocusRequested?.Invoke(AuthEditorField.CallbackUrl);
                break;
            case RequestFailureAction.OpenRequestSettings:
            case RequestFailureAction.OpenAppSettings:
                FailureActionRequested?.Invoke(this, new RequestFailureActionEventArgs(action, failure.Model));
                break;
        }
    }

    // Without a browser the user can still open the address themselves; the callback listener waits either way. Runs on the UI thread, as OAuth2Service
    // opens the browser before its first await.
    private async Task OpenBrowserAsync(Uri uri)
    {
        if (await _openBrowser(uri))
        {
            return;
        }

        AuthorizationUrl = uri.AbsoluteUri;
        TokenStatus = "Couldn't open a browser. Open this address to sign in:";
    }

    [RelayCommand]
    private Task CopyAuthorizationUrl() => AuthorizationUrl is { } url ? _copyText(url) : Task.CompletedTask;

    [RelayCommand]
    private void ClearToken()
    {
        OAuthAccessToken = "";
        _refreshToken = null;
        _expiresAt = null;
        TokenStatus = "";
        Failure = null;
        OnPropertyChanged(nameof(TokenExpiry));
    }
}
