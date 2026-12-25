using System.Net;
using System.Net.Sockets;
using System.Text;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Variables;
using Hermes.TestSupport;
using Microsoft.Extensions.Time.Testing;

namespace Hermes.Core.Tests;

/// <summary>Only the callback with this sign-in's state ends the wait for the authorization redirect.</summary>
public sealed class OAuth2CallbackStateTests : IDisposable
{
    private const string State = "expected-state";
    private const string TimeoutMessage = "Timed out waiting for authorization.";
    private static readonly TimeSpan TestLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PastTheAuthorizationTimeout = TimeSpan.FromMinutes(6);

    private readonly FakeTimeProvider _clock = new();
    private readonly HttpClient _browser = new() { Timeout = TestLimit };
    private readonly int _callbackPort = ClosedPort.Find();
    private readonly LocalHttpServer _tokenServer;
    private readonly OAuth2Service _oauth;
    private string? _exchangedForm;

    public OAuth2CallbackStateTests()
    {
        _oauth = new OAuth2Service(_clock);
        _tokenServer = new LocalHttpServer(async (context, stop) =>
        {
            using var reader = new StreamReader(context.Request.InputStream);
            _exchangedForm = await reader.ReadToEndAsync(stop);
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync("{\"access_token\":\"t\"}"u8.ToArray(), stop);
            context.Response.Close();
        });
    }

    public void Dispose()
    {
        _oauth.Dispose();
        _browser.Dispose();
        _tokenServer.Dispose();
    }

    private sealed record CallbackAnswer(HttpStatusCode Status, string Page);

    private async Task<CallbackAnswer> CallBackAsync(string query)
    {
        using var response = await _browser.GetAsync($"http://localhost:{_callbackPort}/callback{query}", TestContext.Current.CancellationToken);
        return new CallbackAnswer(response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>Runs the flow and lets <paramref name="browse"/> play the part of everything that calls back.</summary>
    private async Task<OAuth2TokenResult> SignInAsync(Func<CancellationTokenSource, Task> browse)
    {
        // A flow that wrongly keeps waiting ends as a failed assertion, not as a hung test run.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TestLimit);
        var config = new OAuth2Auth
        {
            GrantType = OAuth2GrantType.AuthorizationCode,
            AuthUrl = "https://auth.test/authorize",
            AccessTokenUrl = _tokenServer.Url + "token",
            ClientId = "client",
            RedirectUri = $"http://localhost:{_callbackPort}/callback",
            State = State,
        };
        var browsing = Task.CompletedTask;
        var result = await _oauth.GetTokenAsync(config, VariableScope.Empty, _ =>
        {
            browsing = Task.Run(() => browse(limit), TestContext.Current.CancellationToken);
            return Task.CompletedTask;
        }, verifySsl: true, limit.Token);
        await browsing;
        return result;
    }

    [Theory]
    [InlineData("")]
    [InlineData("?code=stolen")]
    [InlineData("?code=stolen&state=wrong-marker")]
    [InlineData("?error=injected-marker")]
    [InlineData("?error=injected-marker&state=wrong-marker")]
    [InlineData("?code=stolen&state=expected-state&state=expected-state")]
    public async Task A_callback_without_the_right_state_is_refused_and_the_sign_in_goes_on(string badQuery)
    {
        var result = await SignInAsync(async _ =>
        {
            var refused = await CallBackAsync(badQuery);
            Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
            Assert.DoesNotContain("marker", refused.Page);
            Assert.DoesNotContain("stolen", refused.Page);

            var accepted = await CallBackAsync($"?code=real-code&state={State}");
            Assert.Equal(HttpStatusCode.OK, accepted.Status);
        });

        Assert.Null(result.Failure);
        Assert.Equal("t", result.AccessToken);
        Assert.Contains("code=real-code", _exchangedForm);
    }

    [Fact]
    public async Task An_error_with_the_right_state_ends_the_sign_in()
    {
        var result = await SignInAsync(async _ => await CallBackAsync($"?error=access_denied&state={State}"));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal("Access was denied", failure.Headline);
        Assert.Null(_exchangedForm);
    }

    [Fact]
    public async Task The_right_state_without_a_code_or_an_error_ends_the_sign_in()
    {
        var result = await SignInAsync(async _ => await CallBackAsync($"?state={State}"));

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.Equal("Authorization response did not contain a code.", failure.Facts);
    }

    [Fact]
    public async Task Clients_that_hang_up_or_stall_do_not_stop_the_redirect()
    {
        using var stalled = new TcpClient();
        var result = await SignInAsync(async _ =>
        {
            foreach (var path in new[] { "/callback?state=wrong", "/favicon.ico" })
            {
                using var hangUp = new TcpClient();
                await hangUp.ConnectAsync("localhost", _callbackPort, TestContext.Current.CancellationToken);
                await hangUp.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: localhost:{_callbackPort}\r\n\r\n"),
                    TestContext.Current.CancellationToken);
                // Closes with a reset, so writing the answer fails.
                hangUp.LingerState = new LingerOption(true, 0);
            }

            // Announces a body that never comes and never reads the answer.
            await stalled.ConnectAsync("localhost", _callbackPort, TestContext.Current.CancellationToken);
            await stalled.GetStream().WriteAsync(
                Encoding.ASCII.GetBytes($"POST /callback HTTP/1.1\r\nHost: localhost:{_callbackPort}\r\nContent-Length: 100000\r\n\r\n"),
                TestContext.Current.CancellationToken);

            await CallBackAsync($"?code=real-code&state={State}");
        });

        Assert.Equal("t", result.AccessToken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_timeout_message_says_when_a_wrong_state_was_received(bool wrongStateReceived)
    {
        var result = await SignInAsync(async _ =>
        {
            // Answered only once the wait has started, so the clock is moved during the wait.
            await CallBackAsync(wrongStateReceived ? "?code=c" : "/elsewhere");
            _clock.Advance(PastTheAuthorizationTimeout);
        });

        var failure = Assert.IsType<RequestFailure>(result.Failure);
        Assert.StartsWith(TimeoutMessage, failure.Facts);
        Assert.Equal(wrongStateReceived, failure.Facts.Contains("wrong state"));
        Assert.Equal([RequestFailureAction.Retry], failure.Actions);
    }

    [Fact]
    public async Task Bad_callbacks_do_not_restart_the_timeout()
    {
        var almostExpired = TimeSpan.FromMinutes(4);
        var result = await SignInAsync(async _ =>
        {
            await CallBackAsync("?code=c");
            _clock.Advance(almostExpired);
            await CallBackAsync("?code=c");
            _clock.Advance(PastTheAuthorizationTimeout - almostExpired);
        });

        Assert.StartsWith(TimeoutMessage, Assert.IsType<RequestFailure>(result.Failure).Facts);
    }

    [Fact]
    public async Task Cancel_still_works_after_bad_callbacks()
    {
        var result = await SignInAsync(async cancel =>
        {
            await CallBackAsync("?error=x");
            await cancel.CancelAsync();
        });

        Assert.True(result.IsCancelled);
    }
}
