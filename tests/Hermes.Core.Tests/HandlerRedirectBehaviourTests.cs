using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.TestSupport;

namespace Hermes.Core.Tests;

/// <summary>
/// What .NET's own redirect handling does with credentials. It is why requests don't use it: a change here after a
/// .NET update means the reasons given in <c>RedirectFollower</c> need another look.
/// </summary>
public sealed class HandlerRedirectBehaviourTests : IDisposable
{
    private readonly RecordingHttpServer _server = new();
    private readonly HttpClientProvider _clients = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_handler_drops_only_the_authorization_headers_and_does_so_on_every_redirect(bool toOtherHost)
    {
        _server.Answer("/start", 302, $"Location: {(toOtherHost ? _server.OtherHostUrl : _server.Url)}/end");
        var request = new PreparedRequest { Url = _server.Url + "/start" };
        request.Headers.Add(new KeyValueItem("Authorization", "Bearer abc"));
        request.Headers.Add(new KeyValueItem("Proxy-Authorization", "Basic abc"));
        request.Headers.Add(new KeyValueItem("Cookie", "typed=1"));
        request.Headers.Add(new KeyValueItem("X-Api-Key", "typed-key"));
        request.Headers.Add(new KeyValueItem("X-Service-Token", "added-by-auth"));

        using var message = HttpMessageFactory.Create(request);
        using var response = await _clients.Get(followRedirects: true, verifySsl: true).SendAsync(message, TestContext.Current.CancellationToken);

        var redirected = _server.Requests[1];
        Assert.Equal("/end", redirected.Target);
        Assert.Null(redirected.Header("Authorization"));
        Assert.Null(redirected.Header("Proxy-Authorization"));
        // These three reach the other host too.
        Assert.Equal("typed=1", redirected.Header("Cookie"));
        Assert.Equal("typed-key", redirected.Header("X-Api-Key"));
        Assert.Equal("added-by-auth", redirected.Header("X-Service-Token"));
    }

    public void Dispose()
    {
        _server.Dispose();
        _clients.Dispose();
    }
}
