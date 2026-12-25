using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Auth;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;

namespace Hermes.App.ViewModels;

/// <summary>
/// Getting an OAuth 2.0 token: runs the request, can cancel it, and shows how it goes, the address to sign in at and
/// why it failed. What happens with the token is up to the caller.
/// </summary>
public sealed partial class OAuth2TokenRequestViewModel : ObservableObject, IDisposable
{
    private readonly OAuth2Service _oauth;
    private readonly BrowserOpener _openBrowser;
    private readonly TextCopier _copyText;
    private readonly IAuthEditorContext _context;
    private CancellationTokenSource? _cancellation;

    public OAuth2TokenRequestViewModel(OAuth2Service oauth, BrowserOpener openBrowser, TextCopier copyText, IAuthEditorContext context)
    {
        _oauth = oauth;
        _openBrowser = openBrowser;
        _copyText = copyText;
        _context = context;
    }

    [ObservableProperty] public partial bool IsRunning { get; set; }

    [ObservableProperty] public partial string Status { get; set; } = "";

    /// <summary>The sign-in address, shown while waiting for authorization when no browser could be opened.</summary>
    [ObservableProperty] public partial string? AuthorizationUrl { get; set; }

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

    /// <summary>
    /// Gets a token with these settings. Completes with null when it was cancelled or failed; <see cref="Status"/> and
    /// <see cref="Failure"/> tell which.
    /// </summary>
    public async Task<OAuth2TokenResult?> RunAsync(OAuth2Auth settings)
    {
        IsRunning = true;
        Failure = null;
        Status = settings.GrantType == OAuth2GrantType.AuthorizationCode
            ? "Waiting for authorization in your browser…"
            : "Requesting token…";
        _cancellation = new CancellationTokenSource();
        try
        {
            var result = await _oauth.GetTokenAsync(settings, _context.BuildScope(), OpenBrowserAsync, _context.VerifySsl,
                _cancellation.Token, _context.SslSource);
            if (result.IsSuccess)
            {
                Status = "Token received.";
                return result;
            }

            if (result.IsCancelled)
            {
                Status = "Cancelled.";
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
            IsRunning = false;
            AuthorizationUrl = null;
            _cancellation.Dispose();
            _cancellation = null;
        }

        return null;
    }

    /// <summary>Forgets how the last attempt went.</summary>
    public void Clear()
    {
        Status = "";
        Failure = null;
    }

    /// <summary>Cancels a token request in progress, which also stops the callback listener and frees its port.</summary>
    public void Dispose() => Cancel();

    [RelayCommand]
    private void Cancel() => _cancellation?.Cancel();

    [RelayCommand]
    private Task CopyAuthorizationUrl() => AuthorizationUrl is { } url ? _copyText(url) : Task.CompletedTask;

    private void ShowFailure(RequestFailure failure)
    {
        Status = "";
        Failure = new RequestFailureViewModel(failure, text => _copyText(text));
    }

    // Without a browser the user can still sign in by opening the address themselves: the callback listener waits
    // either way. Runs on the UI thread, as OAuth2Service opens the browser before its first await.
    private async Task OpenBrowserAsync(Uri uri)
    {
        if (await _openBrowser(uri))
        {
            return;
        }

        AuthorizationUrl = uri.AbsoluteUri;
        Status = "Couldn't open a browser. Open this address to sign in:";
    }
}
