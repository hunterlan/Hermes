using System.Net;
using System.Net.Sockets;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Variables;
using Hermes.TestSupport;

namespace Hermes.Core.Tests;

/// <summary>Auth URL and Access Token URL must be web addresses before anything is opened or sent.</summary>
public sealed class OAuth2UrlSchemeTests : IDisposable
{
    private const string TokenUrlSchemeMessage = "Access Token URL must start with http:// or https://";
    private const string AuthUrlSchemeMessage = "Auth URL must start with http:// or https://";

    private readonly OAuth2Service _oauth = new();

    public void Dispose() => _oauth.Dispose();

    private async Task<(OAuth2TokenResult Result, List<Uri> OpenedUrls)> GetTokenAsync(OAuth2Auth config, CancellationTokenSource? cancelOnOpen = null)
    {
        // A flow that wrongly starts waiting for the browser ends as a failed assertion, not as a hung test run.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken,
            cancelOnOpen?.Token ?? CancellationToken.None);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        var openedUrls = new List<Uri>();
        var result = await _oauth.GetTokenAsync(config, VariableScope.Empty, uri =>
        {
            openedUrls.Add(uri);
            cancelOnOpen?.Cancel();
            return Task.CompletedTask;
        }, verifySsl: true, limit.Token);
        return (result, openedUrls);
    }

    private static OAuth2Auth ClientCredentials(string tokenUrl) =>
        new() { GrantType = OAuth2GrantType.ClientCredentials, AccessTokenUrl = tokenUrl, ClientId = "client" };

    private static OAuth2Auth Password(string tokenUrl) =>
        new() { GrantType = OAuth2GrantType.Password, AccessTokenUrl = tokenUrl, ClientId = "client", Username = "user", Password = "secret" };

    private static OAuth2Auth AuthorizationCode(string authUrl, string tokenUrl, string redirectUri) =>
        new()
        {
            GrantType = OAuth2GrantType.AuthorizationCode,
            AuthUrl = authUrl,
            AccessTokenUrl = tokenUrl,
            ClientId = "client",
            RedirectUri = redirectUri,
        };

    [Theory]
    [InlineData("file:///etc/hosts")]
    [InlineData("myapp://token")]
    public async Task Access_token_url_with_another_scheme_is_refused_for_client_credentials(string tokenUrl)
    {
        var (result, _) = await GetTokenAsync(ClientCredentials(tokenUrl));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal(TokenUrlSchemeMessage, failure.Facts);
        Assert.Null(result.AccessToken);
    }

    [Theory]
    [InlineData("file:///etc/hosts")]
    [InlineData("myapp://token")]
    public async Task Access_token_url_with_another_scheme_is_refused_for_password(string tokenUrl)
    {
        var (result, _) = await GetTokenAsync(Password(tokenUrl));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal(TokenUrlSchemeMessage, failure.Facts);
    }

    [Theory]
    [InlineData("file:///etc/hosts")]
    [InlineData("myapp://token")]
    public async Task Access_token_url_with_another_scheme_is_refused_before_the_browser_opens(string tokenUrl)
    {
        var redirectPort = ClosedPort.Find();
        var (result, openedUrls) = await GetTokenAsync(
            AuthorizationCode("https://auth.test/authorize", tokenUrl, $"http://localhost:{redirectPort}/callback"));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal(TokenUrlSchemeMessage, failure.Facts);
        Assert.Empty(openedUrls);
    }

    [Theory]
    [InlineData("file:///etc/hosts")]
    [InlineData("myapp://authorize")]
    public async Task Auth_url_with_another_scheme_is_refused_before_the_browser_opens(string authUrl)
    {
        // The redirect port is taken: a check that ran after the listener would report the port instead.
        var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        try
        {
            var port = ((IPEndPoint)taken.LocalEndpoint).Port;
            var (result, openedUrls) = await GetTokenAsync(
                AuthorizationCode(authUrl, "https://auth.test/token", $"http://localhost:{port}/callback"));

            var failure = Assert.IsType<RequestFailure>(result.Failure);
            Assert.Equal(AuthUrlSchemeMessage, failure.Facts);
            Assert.DoesNotContain("already in use", failure.Headline);
            Assert.Empty(openedUrls);
        }
        finally
        {
            taken.Stop();
        }
    }

    [Theory]
    [InlineData("http://auth.test/authorize")]
    [InlineData("https://auth.test/authorize")]
    public async Task Auth_url_with_a_web_scheme_is_opened_in_the_browser(string authUrl)
    {
        using var cancel = new CancellationTokenSource();
        var redirectPort = ClosedPort.Find();
        var (result, openedUrls) = await GetTokenAsync(
            AuthorizationCode(authUrl, "https://auth.test/token", $"http://localhost:{redirectPort}/callback"), cancel);

        var opened = Assert.Single(openedUrls);
        Assert.StartsWith(authUrl, opened.AbsoluteUri, StringComparison.Ordinal);
        Assert.True(result.IsCancelled);
    }
}
