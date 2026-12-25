using System.IO.Compression;
using System.Net;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Requests;
using Hermes.TestSupport;

namespace Hermes.Core.Tests;

/// <summary>Reading a response stops at the size limit, against a server that streams its answers.</summary>
public sealed class ResponseSizeLimitTests : IDisposable
{
    private const int LimitBytes = 200_000;
    private const byte Filler = (byte)'a';

    /// <summary>More than could ever be allocated up front, so reading into a buffer of this size would fail.</summary>
    private const long HugeContentLength = 50L * 1024 * 1024 * 1024;

    /// <summary>What the compressed answer expands to: 100 times the limit, from some 20 KB on the wire.</summary>
    private const int ExpandedBytes = 100 * LimitBytes;

    private readonly LocalHttpServer _server = new(ServeAsync);
    private readonly HttpClientProvider _clients = new();

    private static async Task ServeAsync(HttpListenerContext ctx, CancellationToken stop)
    {
        var path = ctx.Request.Url!.AbsolutePath;
        var output = ctx.Response.OutputStream;
        switch (path)
        {
            case "/endless-announced":
                ctx.Response.ContentLength64 = HugeContentLength;
                await WriteUntilDisconnectedAsync(output, stop);
                break;
            case "/endless-chunked":
                ctx.Response.SendChunked = true;
                await WriteUntilDisconnectedAsync(output, stop);
                break;
            case "/gzip":
                var compressed = new MemoryStream();
                await using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
                {
                    await gzip.WriteAsync(Fill(ExpandedBytes), stop);
                }

                ctx.Response.AppendHeader("Content-Encoding", "gzip");
                ctx.Response.ContentLength64 = compressed.Length;
                await output.WriteAsync(compressed.ToArray(), stop);
                break;
            default:
                var body = Fill(int.Parse(path[1..]));
                ctx.Response.ContentLength64 = body.Length;
                await output.WriteAsync(body, stop);
                break;
        }
        ctx.Response.Close();
    }

    private static async Task WriteUntilDisconnectedAsync(Stream output, CancellationToken stop)
    {
        var chunk = Fill(64 * 1024);
        while (true)
        {
            await output.WriteAsync(chunk, stop);
        }
    }

    private static byte[] Fill(int size)
    {
        var bytes = new byte[size];
        Array.Fill(bytes, Filler);
        return bytes;
    }

    private async Task<ResponseModel> GetAsync(string path)
    {
        // A reader that doesn't stop ends as a failed assertion, not as a hung test run.
        using var timeLimit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeLimit.CancelAfter(TimeSpan.FromSeconds(30));
        var request = new PreparedRequest { Url = _server.Url + path, MaxResponseBytes = LimitBytes };
        var result = await new RequestExecutor(_clients).ExecuteAsync(request, timeLimit.Token);
        Assert.Null(result.Failure);
        return Assert.IsType<ResponseModel>(result.Response);
    }

    [Fact]
    public async Task A_larger_response_stops_at_the_limit_and_keeps_its_announced_size()
    {
        var response = await GetAsync("endless-announced");

        Assert.True(response.IsBodyTruncated);
        Assert.Equal(Fill(LimitBytes), response.Body);
        Assert.Equal(HugeContentLength, response.FullBodySize);
    }

    [Fact]
    public async Task A_larger_response_without_a_content_length_has_no_full_size()
    {
        var response = await GetAsync("endless-chunked");

        Assert.True(response.IsBodyTruncated);
        Assert.Equal(LimitBytes, response.BodySize);
        Assert.Null(response.FullBodySize);
    }

    [Fact]
    public async Task A_compressed_response_is_limited_by_its_decompressed_size()
    {
        var response = await GetAsync("gzip");

        Assert.True(response.IsBodyTruncated);
        Assert.Equal(Fill(LimitBytes), response.Body);
        // The compressed size isn't the size of the body.
        Assert.Null(response.FullBodySize);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(LimitBytes - 1)]
    [InlineData(LimitBytes)]
    public async Task A_response_up_to_the_limit_is_complete(int size)
    {
        var response = await GetAsync(size.ToString());

        Assert.False(response.IsBodyTruncated);
        Assert.Equal(Fill(size), response.Body);
        Assert.Null(response.FullBodySize);
    }

    [Fact]
    public async Task One_byte_over_the_limit_is_truncated()
    {
        var response = await GetAsync((LimitBytes + 1).ToString());

        Assert.True(response.IsBodyTruncated);
        Assert.Equal(LimitBytes, response.BodySize);
        Assert.Equal(LimitBytes + 1, response.FullBodySize);
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(0, ResponseSizeLimit.MinMb)]
    [InlineData(-5, ResponseSizeLimit.MinMb)]
    [InlineData(int.MaxValue, ResponseSizeLimit.MaxMb)]
    public void The_setting_reaches_the_request_and_a_hand_edited_one_is_kept_in_range(int setting, int expectedMb)
    {
        var context = new RequestContext { Settings = new AppSettings { MaxResponseSizeMb = setting } };

        var prepared = RequestPreparer.Prepare(new HttpRequestModel { Url = "http://x" }, context);

        Assert.Equal(expectedMb * 1024L * 1024, prepared.MaxResponseBytes);
    }

    public void Dispose()
    {
        _server.Dispose();
        _clients.Dispose();
    }
}
