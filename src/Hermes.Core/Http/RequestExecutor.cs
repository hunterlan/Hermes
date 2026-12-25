using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using Hermes.Core.Models;

namespace Hermes.Core.Http;

public sealed class RequestExecutor(HttpClientProvider clients, TimeProvider? timeProvider = null) : IRequestExecutor
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<ExecutionResult> ExecuteAsync(PreparedRequest request, CancellationToken cancellationToken)
    {
        HttpRequestMessage message;
        try
        {
            message = HttpMessageFactory.Create(request);
        }
        catch (Exception ex) when (ex is UriFormatException or BodyFileException or InvalidHeaderException or IOException
                                       or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            return new ExecutionResult { Failure = RequestBuildFailureDescriber.Describe(ex, request), ResolvedUrl = request.Url };
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (request.TimeoutMs > 0)
        {
            timeout.CancelAfter(request.TimeoutMs);
        }

        // Redirects are followed here, not by the client, so credentials can be kept from other hosts.
        var client = clients.Get(followRedirects: false, request.VerifySsl);
        var requestedUri = message.RequestUri!;
        var redirects = new RedirectFollower(request, requestedUri);
        var startTimestamp = Stopwatch.GetTimestamp();
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var response = await SendFollowingRedirectsAsync(client, request, message, redirects, timeout.Token).ConfigureAwait(false);
            var ttfb = stopwatch.Elapsed;
            var body = await ResponseBodyReader.ReadAsync(response.Content, request.MaxResponseBytes, timeout.Token).ConfigureAwait(false);
            var total = stopwatch.Elapsed;

            var finalUri = redirects.Current.Uri;
            return new ExecutionResult
            {
                ResolvedUrl = request.Url,
                Response = new ResponseModel
                {
                    StatusCode = (int)response.StatusCode,
                    ReasonPhrase = response.ReasonPhrase ?? response.StatusCode.ToString(),
                    HttpVersion = $"HTTP/{response.Version}",
                    Headers = CollectHeaders(response),
                    HeadersSize = EstimateHeadersSize(response),
                    Body = body.Bytes,
                    IsBodyTruncated = body.IsTruncated,
                    FullBodySize = body.FullSize,
                    ContentType = response.Content.Headers.ContentType?.MediaType,
                    Charset = response.Content.Headers.ContentType?.CharSet,
                    FinalUri = finalUri,
                    WithheldHeaders = redirects.WithheldHeaders,
                    TimeToFirstByte = ttfb,
                    TotalTime = total,
                    Cookies = CollectCookies(finalUri),
                },
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new ExecutionResult { Cancelled = true, ResolvedUrl = request.Url };
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && request.TimeoutMs > 0)
        {
            // Only the request's own timer gets this wording; any other cancellation is the connection giving up (below).
            return new ExecutionResult { Failure = RequestFailure.FromMessage($"Request timed out after {request.TimeoutMs} ms."), ResolvedUrl = request.Url };
        }
        catch (BodyFileException ex)
        {
            // The file was there for the first request and gone for the redirected one.
            var failure = RequestBuildFailureDescriber.Describe(ex, request) with { NothingWasSent = false };
            return new ExecutionResult { Failure = failure, ResolvedUrl = request.Url };
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or SocketException or OperationCanceledException)
        {
            return new ExecutionResult { Failure = Describe(ConnectionSetupFailure.Wrap(ex), requestedUri, redirects.Current.Uri, startTimestamp), ResolvedUrl = request.Url };
        }
    }

    /// <summary>
    /// Sends <paramref name="message"/> and then what its redirects ask for. Takes over the message; the one sent last
    /// is disposed with it, which leaves its response readable.
    /// </summary>
    private static async Task<HttpResponseMessage> SendFollowingRedirectsAsync(HttpClient client, PreparedRequest request,
        HttpRequestMessage message, RedirectFollower redirects, CancellationToken cancellationToken)
    {
        while (true)
        {
            using (message)
            {
                var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!redirects.TryFollow(response))
                {
                    return response;
                }

                response.Dispose();
            }
            message = HttpMessageFactory.Create(request, redirects.Current);
        }
    }

    private static List<KeyValueItem> CollectHeaders(HttpResponseMessage response)
    {
        var list = new List<KeyValueItem>();
        foreach (var h in response.Headers)
        {
            foreach (var v in h.Value)
            {
                list.Add(new KeyValueItem(h.Key, v));
            }
        }

        foreach (var h in response.Content.Headers)
        {
            foreach (var v in h.Value)
            {
                list.Add(new KeyValueItem(h.Key, v));
            }
        }

        return list;
    }

    private static long EstimateHeadersSize(HttpResponseMessage response)
    {
        // "HTTP/1.1 200 OK\r\n" + "Name: value\r\n" per header + "\r\n"
        long size = 9 + 4 + (response.ReasonPhrase?.Length ?? 0) + 2 + 2;
        foreach (var h in response.Headers.Concat(response.Content.Headers))
        {
            foreach (var v in h.Value)
            {
                size += h.Key.Length + 2 + v.Length + 2;
            }
        }

        return size;
    }

    private List<ResponseCookie> CollectCookies(Uri uri) =>
        clients.Cookies.GetCookies(uri).Select(c => new ResponseCookie
        {
            Name = c.Name,
            Value = c.Value,
            Domain = c.Domain,
            Path = c.Path,
            Expires = c.Expires == DateTime.MinValue ? null : c.Expires,
            HttpOnly = c.HttpOnly,
            Secure = c.Secure,
        }).ToList();

    private RequestFailure Describe(Exception ex, Uri requestedUri, Uri attemptedUri, long startTimestamp)
    {
        if (NetworkFailureClassifier.Classify(ex) == NetworkFailureCause.SecureConnectionFailed)
        {
            // The handshake that failed was with the address the last redirect led to.
            var facts = clients.CertificateFailures.Find(attemptedUri.IdnHost, startTimestamp);
            if (facts is not null)
            {
                return CertificateFailureDescriber.Describe(facts, FindTlsMessage(ex), _timeProvider.GetLocalNow().DateTime, requestedUri, attemptedUri);
            }

            var failure = CertificateFailureDescriber.Describe(null, FindTlsMessage(ex), _timeProvider.GetLocalNow().DateTime, requestedUri, attemptedUri);
            return WithNetworkDetails(failure, ex, requestedUri, attemptedUri);
        }
        return NetworkFailureDescriber.Describe(ex, requestedUri, attemptedUri);
    }

    /// <summary>
    /// For a handshake that failed without a certificate check: the exception chain in Details, as for other network
    /// failures, and the innermost message as the original one. Plain HTTP on an HTTPS URL can be fixed in the URL,
    /// unless a redirect led there: then the facts say so, the first request went out, and the URL isn't the culprit.
    /// </summary>
    private static RequestFailure WithNetworkDetails(RequestFailure failure, Exception ex, Uri requestedUri, Uri attemptedUri)
    {
        var redirected = requestedUri != attemptedUri;
        return failure with
        {
            Facts = redirected ? RedirectNote.Prepend(attemptedUri.IdnHost, failure.Facts) : failure.Facts,
            NothingWasSent = !redirected,
            Details = [.. failure.Details, new FailureDetail("Error", NetworkFailureClassifier.DescribeChain(ex))],
            OriginalMessage = ExceptionText.Innermost(ex),
            Actions = failure.Kind == RequestFailureKind.PlainHttpAnswered && !redirected ? [RequestFailureAction.EditUrl] : [],
        };
    }

    /// <summary>The message of the TLS exception itself, which says more than the "see inner exception" around it.</summary>
    internal static string FindTlsMessage(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is AuthenticationException)
            {
                return current.Message;
            }
        }
        return ExceptionText.Flatten(ex);
    }
}
