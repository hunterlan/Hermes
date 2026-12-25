using System.Text.RegularExpressions;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Requests;
using Hermes.TestSupport;

namespace Hermes.Core.Tests;

/// <summary>
/// Redirects followed by Hermes: credentials stay with the first server, and everything else is as .NET's handler does
/// it, checked by sending the same request both ways.
/// </summary>
public sealed partial class RedirectTests : IDisposable
{
    private readonly RecordingHttpServer _server = new();
    private readonly HttpClientProvider _clients = new();
    private readonly string _directory = Directory.CreateTempSubdirectory("hermes-redirect-").FullName;

    [GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}")]
    private static partial Regex MultipartBoundary();

    private sealed record Observation(int Status, Uri? FinalUri, IReadOnlyList<string> Requests);

    private Task<ExecutionResult> Send(PreparedRequest request, CancellationToken? cancellationToken = null) =>
        new RequestExecutor(_clients).ExecuteAsync(request, cancellationToken ?? TestContext.Current.CancellationToken);

    private async Task<ResponseModel> SendExpectingResponse(PreparedRequest request)
    {
        var result = await Send(request);
        Assert.Null(result.Failure);
        return Assert.IsType<ResponseModel>(result.Response);
    }

    private PreparedRequest Request(string path, string method = "GET", params KeyValueItem[] headers)
    {
        var request = new PreparedRequest { Method = method, Url = _server.Url + path };
        request.Headers.AddRange(headers);
        return request;
    }

    private static HttpRequestModel WithApiKey(string url) => new()
    {
        Url = url,
        Headers = [new("Cookie", "typed=1"), new("x-api-key", "typed"), new("Proxy-Authorization", "Basic x"), new("X-Plain", "stays")],
        Auth = new AuthConfig { Type = AuthType.ApiKey, ApiKey = { Key = "X-Service-Token", Value = "secret" } },
    };

    // ---- credentials ----

    [Fact]
    public async Task Another_host_gets_no_credentials_and_the_response_names_them()
    {
        _server.Answer("/start", 302, $"Location: {_server.OtherHostUrl}/end");

        var response = await SendExpectingResponse(RequestPreparer.Prepare(WithApiKey(_server.Url + "/start"), RequestContext.Empty));

        Assert.Equal("secret", _server.Requests[0].Header("X-Service-Token"));
        Assert.Equal("typed=1", _server.Requests[0].Header("Cookie"));
        var redirected = _server.Requests[1];
        Assert.All(["X-Service-Token", "Cookie", "X-Api-Key", "Proxy-Authorization"], name => Assert.Null(redirected.Header(name)));
        Assert.Equal("stays", redirected.Header("X-Plain"));
        var host = $"localhost:{_server.Port}";
        Assert.Equal([new("Cookie", host), new("x-api-key", host), new("Proxy-Authorization", host), new("X-Service-Token", host)],
            response.WithheldHeaders);
    }

    [Theory]
    [InlineData(AuthType.Basic)]
    [InlineData(AuthType.Bearer)]
    [InlineData(AuthType.OAuth2)]
    public async Task Another_host_gets_no_authorization_header(AuthType type)
    {
        _server.Answer("/start", 307, $"Location: {_server.OtherHostUrl}/end");
        var model = new HttpRequestModel
        {
            Url = _server.Url + "/start",
            Auth = new AuthConfig { Type = type, Bearer = { Token = "t" }, Basic = { Username = "u" }, OAuth2 = { AccessToken = "t" } },
        };

        await SendExpectingResponse(RequestPreparer.Prepare(model, RequestContext.Empty));

        Assert.NotNull(_server.Requests[0].Header("Authorization"));
        Assert.Null(_server.Requests[1].Header("Authorization"));
    }

    [Fact]
    public async Task Another_port_counts_as_another_host()
    {
        using var other = new RecordingHttpServer();
        _server.Answer("/start", 302, $"Location: {other.Url}/end");

        await SendExpectingResponse(Request("/start", "GET", new KeyValueItem("X-Api-Key", "k")));

        Assert.Null(Assert.Single(other.Requests).Header("X-Api-Key"));
    }

    [Fact]
    public async Task Credentials_stay_out_when_the_chain_returns_to_the_first_host()
    {
        _server.Answer("/start", 302, $"Location: {_server.OtherHostUrl}/away");
        _server.Answer("/away", 302, $"Location: {_server.Url}/back");
        _server.Answer("/back", 302, "Location: /end");

        await SendExpectingResponse(Request("/start", "GET", new KeyValueItem("X-Api-Key", "k")));

        Assert.Equal(["k", null, null, null], _server.Requests.Select(request => request.Header("X-Api-Key")));
    }

    [Fact]
    public async Task The_same_host_keeps_credentials_except_the_authorization_headers()
    {
        _server.Answer("/start", 302, "Location: /end");

        var response = await SendExpectingResponse(RequestPreparer.Prepare(WithApiKey(_server.Url + "/start"), RequestContext.Empty));

        Assert.Equal("secret", _server.Requests[1].Header("X-Service-Token"));
        Assert.Equal("typed=1", _server.Requests[1].Header("Cookie"));
        Assert.Equal("typed", _server.Requests[1].Header("X-Api-Key"));
        Assert.Equal(["Proxy-Authorization"], response.WithheldHeaders!.Select(header => header.Name));
    }

    [Fact]
    public async Task An_api_key_in_the_query_is_not_added_to_the_new_address()
    {
        _server.Answer("/start", 302, $"Location: {_server.OtherHostUrl}/end?a=1");
        var model = new HttpRequestModel
        {
            Url = _server.Url + "/start",
            Auth = new AuthConfig { Type = AuthType.ApiKey, ApiKey = { Key = "key", Value = "secret", AddTo = ApiKeyLocation.Query } },
        };

        await SendExpectingResponse(RequestPreparer.Prepare(model, RequestContext.Empty));

        Assert.Equal(["/start?key=secret", "/end?a=1"], _server.Requests.Select(request => request.Target));
        Assert.DoesNotContain(_server.Requests[1].HeaderLines, line => line.Contains("secret"));
    }

    [Theory]
    [InlineData("http://a.test/", "https://a.test/", true)]
    [InlineData("http://a.test/", "https://A.test/x", true)]
    [InlineData("http://a.test/", "http://a.test:80/x", true)]
    [InlineData("http://a.test:8080/", "https://a.test/", false)]
    [InlineData("http://a.test/", "https://a.test:8443/", false)]
    [InlineData("https://a.test/", "wss://a.test/", false)]
    [InlineData("http://a.test/", "http://b.a.test/", false)]
    [InlineData("https://a.test/", "https://a.test:8443/", false)]
    public void Credentials_go_on_only_to_the_same_site(string from, string to, bool areKept)
    {
        var request = Request("/", "GET", new KeyValueItem("X-Api-Key", "k"));
        var redirects = new RedirectFollower(request, new Uri(from));
        using var response = new HttpResponseMessage(System.Net.HttpStatusCode.Found) { Headers = { Location = new Uri(to) } };

        Assert.True(redirects.TryFollow(response));

        Assert.Equal(areKept, redirects.WithheldHeaders.Count == 0);
        Assert.Equal(areKept, redirects.Current.WithheldRows.Count == 0);
    }

    [Theory]
    [InlineData("http://a.test/")]
    [InlineData("ftp://a.test/")]
    [InlineData("mailto:a@a.test")]
    public void Https_is_never_left_for_an_insecure_scheme(string target)
    {
        var redirects = new RedirectFollower(Request("/"), new Uri("https://a.test/"));
        using var response = new HttpResponseMessage(System.Net.HttpStatusCode.Found) { Headers = { Location = new Uri(target) } };

        Assert.False(redirects.TryFollow(response));
    }

    // ---- the same as .NET's handler ----

    /// <summary>Sends the request with the handler following redirects, then with Hermes, and expects no difference.</summary>
    private async Task<Observation> SendBothWays(PreparedRequest request)
    {
        _server.ClearRequests();
        using var handlerClients = new HttpClientProvider();
        using var message = HttpMessageFactory.Create(request);
        using var handled = await handlerClients.Get(followRedirects: true, verifySsl: true).SendAsync(message, TestContext.Current.CancellationToken);
        var expected = new Observation((int)handled.StatusCode, handled.RequestMessage!.RequestUri, DescribeRequests());

        _server.ClearRequests();
        var response = await SendExpectingResponse(request);
        var actual = new Observation(response.StatusCode, response.FinalUri, DescribeRequests());

        Assert.Equal(expected.Requests, actual.Requests);
        Assert.Equal(expected.Status, actual.Status);
        Assert.Equal(expected.FinalUri?.AbsoluteUri, actual.FinalUri?.AbsoluteUri);
        return actual;
    }

    private List<string> DescribeRequests() => _server.Requests.Select(request => MultipartBoundary().Replace(
        $"{request.Method} {request.Target}\n{string.Join('\n', request.HeaderLines.Order())}\n\n{request.Body}", "boundary")).ToList();

    public static TheoryData<int, string> StatusesAndMethods()
    {
        var data = new TheoryData<int, string>();
        foreach (var status in new[] { 300, 301, 302, 303, 304, 305, 307, 308 })
        {
            foreach (var method in new[] { "GET", "HEAD", "POST", "PUT", "DELETE", "PURGE" })
            {
                data.Add(status, method);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(StatusesAndMethods))]
    public async Task Method_body_and_headers_follow_the_handler(int status, string method)
    {
        _server.Answer("/start", status, "Location: /next");
        _server.Answer("/next", 307, "Location: end");
        var request = Request("/start", method, new("Authorization", "Bearer x"), new("X-Api-Key", "k"), new("Content-Type", "text/csv"),
            new("Content-Language", "en"), new("Transfer-Encoding", "chunked"));
        if (method != "HEAD")
        {
            request.BodyMode = BodyMode.Raw;
            request.RawBody = "a,b";
        }

        await SendBothWays(request);
    }

    [Theory]
    [InlineData("Location: end?x=1")]
    [InlineData("Location: /other#own")]
    [InlineData("Location: ?only=query")]
    [InlineData("Location: ../up")]
    [InlineData("Location: http://[bad")]
    [InlineData("Location:")]
    [InlineData("X-No-Location: 1")]
    public async Task Locations_are_read_as_the_handler_reads_them(string header)
    {
        _server.Answer("/dir/start", 302, header);

        await SendBothWays(Request("/dir/start#fragment"));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    public async Task The_limit_is_the_handlers(int redirects)
    {
        for (var number = 0; number < redirects; number++)
        {
            _server.Answer($"/{number}", 302, $"Location: /{number + 1}");
        }

        var observation = await SendBothWays(Request("/0"));

        Assert.Equal(11, observation.Requests.Count);
        Assert.Equal(redirects == 10 ? 200 : 302, observation.Status);
    }

    [Theory]
    [InlineData("Location: ftp://127.0.0.1/file")]
    [InlineData("Location: mailto:someone@example.test")]
    [InlineData("Location: //")]
    public async Task A_location_that_cannot_be_requested_leaves_the_redirect_as_the_response(string header)
    {
        _server.Answer("/start", 302, header);

        var response = await SendExpectingResponse(Request("/start"));

        Assert.Equal(302, response.StatusCode);
        Assert.Single(_server.Requests);
    }

    [Theory]
    [InlineData(BodyMode.Binary)]
    [InlineData(BodyMode.FormData)]
    public async Task File_bodies_are_sent_again_in_full(BodyMode mode)
    {
        _server.Answer("/start", 307, "Location: /next");
        _server.Answer("/next", 308, $"Location: {_server.OtherHostUrl}/end");
        var request = Request("/start", "POST");
        var file = Path.Combine(_directory, "body.txt");
        File.WriteAllText(file, "from a file");
        request.BodyMode = mode;
        request.BinaryFilePath = file;
        request.FormFields.Add(new KeyValueItem("file", file) { Kind = KeyValueKind.File });

        await SendBothWays(request);

        Assert.Equal(3, _server.Requests.Count);
        Assert.All(_server.Requests, sent => Assert.Contains("from a file", sent.Body));
        // Exclusive access fails while any request still holds the file.
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
    }

    // ---- cookies, time and failures ----

    [Fact]
    public async Task The_jar_works_on_every_hop_and_keeps_to_its_own_domains()
    {
        _server.Answer("/start", 302, "Set-Cookie: first=1; Path=/", "Location: /next");
        _server.Answer("/next", 302, "Set-Cookie: second=2; Path=/", $"Location: {_server.OtherHostUrl}/away");
        _server.Answer("/away", 302, "Set-Cookie: other=3; Path=/", $"Location: {_server.Url}/end");

        var response = await SendExpectingResponse(Request("/start", "GET", new KeyValueItem("Cookie", "typed=0")));

        Assert.Equal(["typed=0", "typed=0; first=1", null, "first=1; second=2"], _server.Requests.Select(request => request.Header("Cookie")));
        Assert.Equal(["first", "second"], response.Cookies.Select(cookie => cookie.Name).Order());
        Assert.Equal(3, _clients.GetAllCookies().Count);
    }

    [Fact]
    public async Task One_timeout_covers_the_chain_and_cancelling_works_after_a_redirect()
    {
        _server.Answer("/start", 302, "Location: /silent");
        _ = _server.NeverAnswer("/silent");
        var request = Request("/start");
        // Long enough to reach the redirect on a busy machine; the test always waits this long.
        request.TimeoutMs = 2000;

        Assert.Contains("timed out after 2000 ms", (await Send(request)).Failure?.Facts);
        Assert.Equal(["/start", "/silent"], _server.Requests.Select(sent => sent.Target));

        request.TimeoutMs = 0;
        var redirectArrived = _server.NeverAnswer("/silent");
        using var cancellation = new CancellationTokenSource();
        var sending = Send(request, cancellation.Token);
        await redirectArrived.WaitAsync(TestContext.Current.CancellationToken);
        cancellation.Cancel();
        Assert.True((await sending).Cancelled);
    }

    [Fact]
    public async Task A_body_file_that_is_gone_after_the_redirect_is_reported_and_something_was_sent()
    {
        var file = Path.Combine(_directory, "gone.txt");
        File.WriteAllText(file, "x");
        _server.Answer("/start", 307, "Location: /end");
        var request = Request("/start", "POST");
        // Pointing at a missing file, since an open one can't be removed on Windows.
        _server.BeforeAnswering = () => request.BinaryFilePath = file + ".missing";
        request.BodyMode = BodyMode.Binary;
        request.BinaryFilePath = file;

        var failure = (await Send(request)).Failure;

        Assert.Equal(RequestFailureKind.BodyFileUnreadable, failure?.Kind);
        Assert.False(failure!.NothingWasSent);
    }

    public void Dispose()
    {
        _server.Dispose();
        _clients.Dispose();
        Directory.Delete(_directory, recursive: true);
    }
}
