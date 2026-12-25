using Hermes.Core.Auth;
using Hermes.Core.Headers;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Secrets;
using Hermes.Core.Variables;
using Hermes.Core.Web;

namespace Hermes.Core.Requests;

public static class RequestPreparer
{
    public const string UserAgent = "HermesRuntime/1.0";

    /// <summary>Headers added automatically unless the user sets them. Shown as "hidden headers" in the UI.</summary>
    public static IReadOnlyList<KeyValueItem> DefaultHeaders { get; } =
    [
        new("User-Agent", UserAgent),
        new("Accept", "*/*"),
        new("Accept-Encoding", "gzip, deflate, br"),
        new("Connection", "keep-alive"),
    ];

    public static PreparedRequest Prepare(HttpRequestModel request, RequestContext context, bool includeDefaultHeaders = true) =>
        Prepare(request, context, RequestContextResolver.BuildScope(context), RequestContextResolver.ResolveAuth(context, request.Auth).Auth, includeDefaultHeaders);

    /// <summary>
    /// The request as it will be sent, for showing before it is: dynamic variables (<c>{{$guid}}</c>, ...) are left as
    /// written, since the values generated when sending will differ.
    /// </summary>
    public static PreparedRequest Preview(HttpRequestModel request, RequestContext context) =>
        Prepare(request, context, RequestContextResolver.BuildScope(context).WithDynamicValuesUnresolved(), RequestContextResolver.ResolveAuth(context, request.Auth).Auth,
            includeDefaultHeaders: true);

    /// <summary>
    /// The request to send, and a copy to show or save in which secret variables and auth credentials are masked.
    /// Both resolve the same texts in the same order with the same dynamic values, so the copy matches what was sent
    /// except for the masked parts.
    /// </summary>
    public static PreparedRequestPair PrepareWithMasked(HttpRequestModel request, RequestContext context)
    {
        var dynamicValues = new DynamicValueLog();
        var auth = RequestContextResolver.ResolveAuth(context, request.Auth).Auth;
        var prepared = Prepare(request, context, RequestContextResolver.BuildScope(context).WithDynamicValues(dynamicValues), auth, includeDefaultHeaders: true);
        var masked = Prepare(request, context, RequestContextResolver.BuildScope(context).WithSecretsMasked().WithDynamicValues(dynamicValues.Replay()), auth,
            includeDefaultHeaders: true);

        // Secret values that reached the request some other way (a copy typed in by hand) are masked by value.
        var scope = RequestContextResolver.BuildScope(context);
        var secretValues = scope.Values.Where(v => scope.IsSecret(v.Key)).Select(v => v.Value)
            .Concat(SecretFields.Values(auth).Select(v => VariableResolver.Resolve(v, scope)))
            .ToList();
        SecretMasker.MaskOccurrences(masked, secretValues);
        return new PreparedRequestPair(prepared, masked) { SecretValues = [.. secretValues, .. SentCredentials(prepared)] };
    }

    /// <summary>
    /// The credentials in the headers as sent, without the scheme: Basic ones are encoded, and ones typed in by hand
    /// are no secret variable, so a server that echoes them would otherwise get them saved.
    /// </summary>
    private static IEnumerable<string> SentCredentials(PreparedRequest request) =>
        request.Headers
            .Where(h => request.OriginOf(h) == PreparedHeaderOrigin.Auth || SensitiveHeaders.IsSensitiveName(h.Key))
            .Select(h => SensitiveHeaders.HasAuthenticationScheme(h.Key) ? h.Value[(h.Value.IndexOf(' ') + 1)..] : h.Value);

    private static PreparedRequest Prepare(HttpRequestModel request, RequestContext context, VariableScope scope, AuthConfig auth,
        bool includeDefaultHeaders)
    {
        string ResolveVariables(string text) => VariableResolver.Resolve(text, scope);

        var prepared = new PreparedRequest
        {
            Method = string.IsNullOrWhiteSpace(request.Method) ? "GET" : ResolveVariables(request.Method).Trim().ToUpperInvariant(),
            BodyMode = request.Body.Mode,
            FollowRedirects = request.Settings.FollowRedirects ?? context.Settings.FollowRedirects,
            VerifySsl = request.Settings.VerifySsl ?? context.Settings.VerifySsl,
            TimeoutMs = request.Settings.TimeoutMs ?? context.Settings.RequestTimeoutMs,
            MaxResponseBytes = ResponseSizeLimit.ToBytes(context.Settings.MaxResponseSizeMb),
        };

        // URL: path variables first (their values may contain variables too), then {{vars}}. A repeated name
        // (possible in imported collections) takes its last value, as in Postman.
        var pathValues = new Dictionary<string, string>();
        foreach (var p in request.PathVariables.Where(p => p.Key.Length > 0))
        {
            pathValues[p.Key] = ResolveVariables(p.Value);
        }

        prepared.Url = UrlUtilities.EnsureScheme(ResolveVariables(UrlUtilities.ReplacePathVariables(request.Url, pathValues)));

        // The request's own headers, then those inherited from its folders and collection. Both win over the
        // automatic ones added below (auth, content type, defaults). The auth-header flag isn't needed here.
        var rowOfHeader = new Dictionary<KeyValueItem, KeyValueItem>(ReferenceEqualityComparer.Instance);
        foreach (var h in HeaderResolver.Resolve(request, context.Folders, context.Collection).HeadersToSend)
        {
            var header = new KeyValueItem(ResolveVariables(h.Key).Trim(), ResolveVariables(h.Value));
            prepared.Headers.Add(header);
            rowOfHeader[header] = h;
        }

        var configuredHeaderCount = prepared.Headers.Count;
        AuthApplier.Apply(auth, scope, prepared);
        prepared.MarkHeadersFrom(configuredHeaderCount, PreparedHeaderOrigin.Auth);

        switch (request.Body.Mode)
        {
            case BodyMode.Raw:
                prepared.RawBody = ResolveVariables(request.Body.Raw);
                AddIfMissing(prepared, "Content-Type", RequestBody.ContentTypeFor(request.Body.RawLanguage), PreparedHeaderOrigin.Body);
                break;
            case BodyMode.UrlEncoded:
                prepared.FormFields.AddRange(ResolveFields(request.Body.UrlEncoded, ResolveVariables));
                AddIfMissing(prepared, "Content-Type", "application/x-www-form-urlencoded", PreparedHeaderOrigin.Body);
                break;
            case BodyMode.FormData:
                foreach (var field in SentFields(request.Body.FormData))
                {
                    var resolved = new KeyValueItem(ResolveVariables(field.Key), ResolveVariables(field.Value)) { Kind = field.Kind };
                    prepared.FormFields.Add(resolved);
                    if (resolved.Kind == KeyValueKind.File)
                    {
                        AddIfUnconfirmed(prepared, field.ImportedFile, field.Value, resolved.Value);
                    }
                }
                // The multipart boundary is generated when sending, so the user's Content-Type can't be honoured.
                foreach (var removed in prepared.Headers.Where(h => string.Equals(h.Key, "Content-Type", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    prepared.Headers.Remove(removed);
                    if (rowOfHeader.TryGetValue(removed, out var row))
                    {
                        prepared.RowsReplacedByBody.Add(row);
                    }
                }
                break;
            case BodyMode.Binary:
                if (request.Body.BinaryFilePath is { } path)
                {
                    prepared.BinaryFilePath = ResolveVariables(path);
                    AddIfUnconfirmed(prepared, request.Body.ImportedBinaryFile, path, prepared.BinaryFilePath);
                }
                break;
        }

        if (includeDefaultHeaders)
        {
            foreach (var h in DefaultHeaders)
            {
                AddIfMissing(prepared, h.Key, h.Value, PreparedHeaderOrigin.Default);
            }
        }

        return prepared;
    }

    private static IEnumerable<KeyValueItem> SentFields(IEnumerable<KeyValueItem> items) =>
        items.Where(i => i.Enabled && i.Key.Length > 0);

    private static IEnumerable<KeyValueItem> ResolveFields(IEnumerable<KeyValueItem> items, Func<string, string> resolve) =>
        SentFields(items).Select(i => new KeyValueItem(resolve(i.Key), resolve(i.Value)) { Kind = i.Kind });

    /// <summary>An empty path reads nothing. The yes holds only while the path still leads to the same file.</summary>
    private static void AddIfUnconfirmed(PreparedRequest request, ImportedFile? imported, string writtenPath, string path)
    {
        if (imported is null || path.Length == 0)
        {
            return;
        }

        var fullPath = ImportedFile.FullPathOf(path);
        if (imported.ConfirmedPath != fullPath)
        {
            request.UnconfirmedUploads.Add(new ImportedUpload(writtenPath, fullPath));
        }
    }

    private static void AddIfMissing(PreparedRequest request, string name, string value, PreparedHeaderOrigin origin)
    {
        if (request.GetHeader(name) is null)
        {
            request.AddAutomaticHeader(new KeyValueItem(name, value), origin);
        }
    }
}
