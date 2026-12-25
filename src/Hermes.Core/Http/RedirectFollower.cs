using System.Net;
using Hermes.Core.Headers;
using Hermes.Core.Models;

namespace Hermes.Core.Http;

/// <summary>
/// Decides where a redirect leads and what may be sent there. Hermes follows redirects itself because .NET's handler
/// drops only the Authorization headers and passes an API key or a typed Cookie on to any host. Everything else is
/// as in the handler: the statuses, the change to GET, the limit, and no redirect from https to http.
/// </summary>
internal sealed class RedirectFollower(PreparedRequest request, Uri requestedUri)
{
    public const int MaxRedirects = 10;

    private static readonly string[] SecureSchemes = [Uri.UriSchemeHttps, Uri.UriSchemeWss];
    private static readonly string[] SupportedSchemes = [Uri.UriSchemeHttp, Uri.UriSchemeWs, .. SecureSchemes];

    private readonly HashSet<KeyValueItem> _withheldRows = new(ReferenceEqualityComparer.Instance);
    private readonly List<WithheldHeader> _withheldHeaders = [];
    private int _redirectCount;

    /// <summary>The request to send now.</summary>
    public RequestHop Current { get; private set; } =
        new(requestedUri, new HttpMethod(request.Method), HasBody: true, new HashSet<KeyValueItem>());

    /// <summary>The credentials left out so far, each with the first address that didn't get it.</summary>
    public IReadOnlyList<WithheldHeader> WithheldHeaders => _withheldHeaders;

    /// <summary>
    /// Moves <see cref="Current"/> to where <paramref name="response"/> redirects. False when it is the final
    /// response: no redirect, one that isn't followed, or one too many.
    /// </summary>
    public bool TryFollow(HttpResponseMessage response)
    {
        if (!request.FollowRedirects || _redirectCount == MaxRedirects || FindTarget(Current.Uri, response) is not { } target)
        {
            return false;
        }

        _redirectCount++;
        WithholdCredentials(target);
        var becomesGet = BecomesGet(response.StatusCode, Current.Method);
        Current = new RequestHop(target, becomesGet ? HttpMethod.Get : Current.Method, Current.HasBody && !becomesGet, _withheldRows);
        return true;
    }

    /// <summary>What is left out stays out for the rest of the chain, also when it returns to the first host.</summary>
    private void WithholdCredentials(Uri target)
    {
        var isSameSite = IsSameSite(Current.Uri, target);
        foreach (var header in request.Headers)
        {
            var isCredential = SensitiveHeaders.IsSensitiveName(header.Key) || request.OriginOf(header) == PreparedHeaderOrigin.Auth;
            // The handler never sends the Authorization headers after a redirect, not even to the same host.
            var isWithheld = isCredential && (!isSameSite || SensitiveHeaders.HasAuthenticationScheme(header.Key));
            if (isWithheld && header.Key.Length > 0 && _withheldRows.Add(header))
            {
                _withheldHeaders.Add(new WithheldHeader(header.Key, FormatHost(target)));
            }
        }
    }

    /// <summary>
    /// Same host, scheme and port. The one exception is a server moving its own visitors from http to https on the
    /// default ports, which only makes the credentials safer.
    /// </summary>
    private static bool IsSameSite(Uri from, Uri to)
    {
        if (!string.Equals(from.IdnHost, to.IdnHost, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var isUpgrade = from.Scheme == Uri.UriSchemeHttp && to.Scheme == Uri.UriSchemeHttps && from.IsDefaultPort && to.IsDefaultPort;
        return isUpgrade || (from.Scheme == to.Scheme && from.Port == to.Port);
    }

    private static Uri? FindTarget(Uri current, HttpResponseMessage response)
    {
        if (response.StatusCode is not (HttpStatusCode.MultipleChoices or HttpStatusCode.Moved or HttpStatusCode.Found
            or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
        {
            return null;
        }

        // Location is null when it is missing or can't be parsed.
        if (response.Headers.Location is not { } location || !Uri.TryCreate(current, location, out var target))
        {
            return null;
        }

        if (!SupportedSchemes.Contains(target.Scheme) || (SecureSchemes.Contains(current.Scheme) && !SecureSchemes.Contains(target.Scheme)))
        {
            return null;
        }

        // A location without a fragment keeps the one it was reached with (RFC 9110, 10.2.2).
        return current.Fragment.Length > 0 && target.Fragment.Length == 0
            ? new UriBuilder(target) { Fragment = current.Fragment }.Uri
            : target;
    }

    private static bool BecomesGet(HttpStatusCode status, HttpMethod method) => status switch
    {
        HttpStatusCode.MultipleChoices or HttpStatusCode.Moved or HttpStatusCode.Found => method == HttpMethod.Post,
        HttpStatusCode.SeeOther => method != HttpMethod.Get && method != HttpMethod.Head,
        _ => false,
    };

    private static string FormatHost(Uri uri) => uri.IsDefaultPort ? uri.IdnHost : NetworkFailureDescriber.FormatEndpoint(uri);
}
