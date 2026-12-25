using System.Net;
using System.Net.Sockets;
using Hermes.Core.Auth;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Variables;
using Hermes.TestSupport;

namespace Hermes.Core.Tests;

/// <summary>What the Auth panel is told when getting a token fails, in the words of the issue.</summary>
public sealed class OAuth2FailureTests : IDisposable
{
    private static readonly string[] TypeNames = ["Exception", "SocketException", "HttpRequestException", "HttpListenerException", "AuthenticationException"];

    private readonly OAuth2Service _oauth = new();

    private async Task<OAuth2TokenResult> GetTokenAsync(OAuth2Auth config, bool verifySsl = true, SslSettingSource sslSource = SslSettingSource.AppWide)
    {
        // A flow that wrongly starts waiting for the browser ends as a failed assertion, not as a hung test run.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        return await _oauth.GetTokenAsync(config, VariableScope.Empty, _ => Task.CompletedTask, verifySsl, limit.Token, sslSource);
    }

    private static OAuth2Auth ClientCredentials(string tokenUrl) =>
        new() { GrantType = OAuth2GrantType.ClientCredentials, AccessTokenUrl = tokenUrl, ClientId = "client" };

    /// <summary>The text the user reads without opening Details.</summary>
    private static string VisibleText(RequestFailure failure) => $"{failure.Headline} {failure.Facts} {failure.ActionCaption}";

    private static void AssertNoTypeNames(RequestFailure failure)
    {
        foreach (var typeName in TypeNames)
        {
            Assert.DoesNotContain(typeName, VisibleText(failure));
        }
    }

    [Fact]
    public async Task Unreachable_token_url_gets_the_same_wording_as_a_request()
    {
        var result = await GetTokenAsync(ClientCredentials($"http://127.0.0.1:{ClosedPort.Find()}/token"));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal(RequestFailureKind.ConnectionRefused, failure.Kind);
        Assert.Equal("Server isn't accepting connections", failure.Headline);
        Assert.StartsWith("Nothing is listening on 127.0.0.1:", failure.Facts);
        AssertNoTypeNames(failure);
    }

    [Fact]
    public async Task A_token_answer_that_is_far_too_large_is_a_failure()
    {
        // One field that a parser would accept, had it been read in full.
        var body = new byte[HttpClientProvider.MaxBufferedResponseBytes + 1];
        Array.Fill(body, (byte)'a');
        "access_token="u8.CopyTo(body);
        using var server = new LocalHttpServer(async (ctx, stop) =>
        {
            ctx.Response.SendChunked = true;
            await ctx.Response.OutputStream.WriteAsync(body, stop);
            ctx.Response.Close();
        });

        var result = await GetTokenAsync(ClientCredentials(server.Url + "token"));

        Assert.Null(result.AccessToken);
        AssertNoTypeNames(Assert.IsType<RequestFailure>(result.Failure));
    }

    [Fact]
    public async Task Certificate_failure_for_an_app_wide_setting_points_to_the_settings()
    {
        using var server = new LocalHttpsServer(TestCertificates.SelfSigned());

        var result = await GetTokenAsync(ClientCredentials(server.Url + "token"));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal(RequestFailureKind.CertificateSelfSigned, failure.Kind);
        Assert.Equal("Certificate is self-signed", failure.Headline);
        Assert.Equal("The app-wide SSL setting applies to token requests.", failure.ActionCaption);
        Assert.Equal([RequestFailureAction.OpenAppSettings], failure.Actions);
        AssertNoTypeNames(failure);
    }

    [Fact]
    public async Task Certificate_failure_for_a_request_override_points_to_the_request_settings()
    {
        using var server = new LocalHttpsServer(TestCertificates.SelfSigned());

        var result = await GetTokenAsync(ClientCredentials(server.Url + "token"), sslSource: SslSettingSource.Request);

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal("Token requests follow this request's SSL setting.", failure.ActionCaption);
        Assert.Equal([RequestFailureAction.OpenRequestSettings], failure.Actions);
    }

    // HttpListener binds only one loopback address for "localhost", so the port must be found taken on either.
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public async Task Callback_port_in_use_asks_for_another_port(string holderAddress)
    {
        var holder = IPAddress.Parse(holderAddress);
        Assert.SkipUnless(holder.AddressFamily == AddressFamily.InterNetwork || Socket.OSSupportsIPv6, "This computer has no IPv6.");
        var taken = new TcpListener(holder, 0);
        taken.Start();
        try
        {
            var port = ((IPEndPoint)taken.LocalEndpoint).Port;
            var config = new OAuth2Auth
            {
                GrantType = OAuth2GrantType.AuthorizationCode,
                AuthUrl = "https://auth.test/authorize",
                AccessTokenUrl = "https://auth.test/token",
                ClientId = "client",
                RedirectUri = $"http://localhost:{port}/callback",
            };

            var result = await GetTokenAsync(config);

            var failure = Assert.IsType<RequestFailure>(result.Failure);
            Assert.Equal(RequestFailureKind.CallbackPortInUse, failure.Kind);
            Assert.Equal($"Port {port} is already in use", failure.Headline);
            Assert.Equal("Choose another callback port.", failure.Facts);
            Assert.Equal([RequestFailureAction.EditCallbackUrl], failure.Actions);
            AssertNoTypeNames(failure);
        }
        finally
        {
            taken.Stop();
        }
    }

    [Fact]
    public async Task Token_endpoint_error_is_shown_as_its_code_and_description()
    {
        using var server = new LocalHttpServer(async (context, stop) =>
        {
            context.Response.StatusCode = 400;
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync("""{"error":"invalid_client","error_description":"Client authentication failed"}"""u8.ToArray(), stop);
            context.Response.Close();
        });

        var result = await GetTokenAsync(ClientCredentials(server.Url + "token"));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal(RequestFailureKind.TokenRequestRefused, failure.Kind);
        Assert.Equal("The token server doesn't accept this client", failure.Headline);
        Assert.Contains("Client authentication failed", failure.Facts);
        Assert.DoesNotContain("{", VisibleText(failure));
        Assert.Contains(failure.Details, detail => detail is { Label: "Error code", Value: "invalid_client" });
        AssertNoTypeNames(failure);
    }

    [Fact]
    public async Task Token_endpoint_error_without_a_description_is_still_explained()
    {
        using var server = new LocalHttpServer(async (context, stop) =>
        {
            context.Response.StatusCode = 400;
            await context.Response.OutputStream.WriteAsync("""{"error":"invalid_client"}"""u8.ToArray(), stop);
            context.Response.Close();
        });

        var result = await GetTokenAsync(ClientCredentials(server.Url + "token"));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal("The token server doesn't accept this client", failure.Headline);
        Assert.DoesNotContain("The server said", failure.Facts);
    }

    [Fact]
    public void Unknown_error_codes_keep_the_code_and_the_description_but_the_headline_is_generic()
    {
        var failure = OAuth2FailureDescriber.FromServerError("tenant_frozen", "Your <tenant> is frozen");

        Assert.Equal("The token server refused the request", failure.Headline);
        Assert.Contains("tenant_frozen", failure.Facts);
        Assert.Contains("Your <tenant> is frozen", failure.Facts);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "401 Unauthorized")]
    [InlineData(HttpStatusCode.Forbidden, "403 Forbidden")]
    public void A_rejection_without_an_oauth_error_says_the_credentials_were_rejected_and_has_no_empty_response_row(HttpStatusCode status, string statusText)
    {
        var failure = Assert.IsType<RequestFailure>(OAuth2Service.ParseTokenResponse("", status).Failure);

        Assert.Equal(RequestFailureKind.TokenRequestRefused, failure.Kind);
        Assert.Equal("The token server rejected the client credentials", failure.Headline);
        Assert.Equal($"It answered {statusText}. Check the Client ID and Client Secret, and Client Authentication.", failure.Facts);
        Assert.Empty(failure.Actions);
        Assert.Equal(statusText, Assert.Single(failure.Details).Value);
        AssertNoTypeNames(failure);
    }

    [Fact]
    public void A_rejection_with_a_body_keeps_the_response_in_details()
    {
        var failure = Assert.IsType<RequestFailure>(OAuth2Service.ParseTokenResponse("<html>Denied</html>", HttpStatusCode.Unauthorized).Failure);

        Assert.Equal("The token server rejected the client credentials", failure.Headline);
        Assert.Equal("<html>Denied</html>", failure.Details.Single(detail => detail.Label == "Response").Value);
    }

    [Fact]
    public void An_oauth_error_in_a_rejection_keeps_the_oauth_wording()
    {
        var failure = Assert.IsType<RequestFailure>(OAuth2Service.ParseTokenResponse("{\"error\":\"invalid_client\"}", HttpStatusCode.Unauthorized).Failure);

        Assert.Equal("The token server doesn't accept this client", failure.Headline);
        Assert.Equal("invalid_client", failure.Details.Single(detail => detail.Label == "Error code").Value);
    }

    [Fact]
    public void An_empty_answer_with_another_status_is_still_not_understood_and_has_no_empty_response_row()
    {
        var failure = Assert.IsType<RequestFailure>(OAuth2Service.ParseTokenResponse("", HttpStatusCode.OK).Failure);

        Assert.Equal(RequestFailureKind.TokenResponseInvalid, failure.Kind);
        Assert.Equal("The token server's answer wasn't understood", failure.Headline);
        Assert.DoesNotContain(failure.Details, detail => detail.Label == "Response");
    }

    [Fact]
    public void A_description_never_becomes_the_headline()
    {
        var failure = OAuth2FailureDescriber.FromServerError("invalid_grant", "Something the server wrote");

        Assert.DoesNotContain("Something the server wrote", failure.Headline);
    }

    [Fact]
    public void The_catch_all_hides_the_exception_under_details()
    {
        var failure = OAuth2FailureDescriber.FromUnexpected(new InvalidOperationException("Object reference not set to an instance of an object."));

        Assert.Equal(RequestFailureKind.UnexpectedTokenFailure, failure.Kind);
        Assert.Equal("Couldn't get a token", failure.Headline);
        Assert.EndsWith("Copy the details if you report this.", failure.Facts);
        Assert.DoesNotContain("Object reference", VisibleText(failure));
        Assert.Contains("Object reference not set", failure.OriginalMessage);
        Assert.Contains(failure.Details, detail => detail is { Label: "Error", Value: "InvalidOperationException" });
    }

    [Fact]
    public void Token_request_redirected_before_a_handshake_failure_names_one_host()
    {
        var failure = OAuth2FailureDescriber.FromNetworkFailure(new System.Security.Authentication.AuthenticationException("bad"),
            new Uri("https://login.example.test/token"), new Uri("https://other.example.test:8443/token"), null, SslSettingSource.AppWide, DateTime.Now);

        Assert.Contains("other.example.test", failure.Facts);
        Assert.DoesNotContain("login.example.test", failure.Facts);
        Assert.Equal("other.example.test:8443", failure.Details[0].Value);
        Assert.Equal("Server", failure.Details[0].Label);
    }

    [Fact]
    public void Timeout_names_the_token_server_the_same_way_as_the_server_row()
    {
        var failure = OAuth2FailureDescriber.FromTimeout(new Uri("https://[::1]:9/token"));

        Assert.Contains("[::1]:9", failure.Facts);
        Assert.Equal([new FailureDetail("Server", "[::1]:9")], failure.Details);
    }

    public void Dispose() => _oauth.Dispose();
}
