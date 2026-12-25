using Hermes.Core.Auth;
using Hermes.Core.Headers;
using Hermes.Core.Models;
using Hermes.Core.Variables;

namespace Hermes.Core.Requests;

/// <summary>Finds the variables a request uses that have nothing to resolve to in its <see cref="RequestContext"/>.</summary>
public static class UnresolvedVariableFinder
{
    /// <summary>Variables used by the request that have no value; they would be sent empty or as literal {{name}} text.</summary>
    public static IReadOnlyList<string> Find(HttpRequestModel model, RequestContext context)
    {
        var scope = RequestContextResolver.BuildScope(context);
        var auth = RequestContextResolver.ResolveAuth(context, model.Auth);
        var headers = RequestContextResolver.ResolveHeaders(context, model, scope, auth);
        IEnumerable<string?> texts =
        [
            model.Url,
            .. model.PathVariables.Select(p => p.Value),
            .. headers.HeadersToSend.SelectMany(h => new[] { h.Key, h.Value }),
            .. BodyTexts(model.Body),
            .. SentAuthTexts(auth, headers),
            model.Method,
        ];
        return texts.SelectMany(text => FindInText(text, scope)).Distinct().ToList();
    }

    private static IEnumerable<string?> BodyTexts(RequestBody body)
    {
        IEnumerable<KeyValueItem> Ticked(IEnumerable<KeyValueItem> rows) => rows.Where(f => f.Enabled);

        return body.Mode switch
        {
            BodyMode.Raw => [body.Raw],
            BodyMode.FormData => Ticked(body.FormData).SelectMany(f => new[] { f.Key, f.Value }).Cast<string?>(),
            BodyMode.UrlEncoded => Ticked(body.UrlEncoded).SelectMany(f => new[] { f.Key, f.Value }).Cast<string?>(),
            BodyMode.Binary => [body.BinaryFilePath],
            _ => [],
        };
    }

    /// <summary>
    /// The auth fields the request sends. None when the user's own header takes the place of the auth header: the auth
    /// isn't sent then, so its variables don't matter.
    /// </summary>
    private static IEnumerable<string> SentAuthTexts(EffectiveAuth auth, EffectiveHeaders headers) =>
        headers.AuthHeaderOverride is null ? AuthFields.Sent(auth.Auth).All : [];

    /// <summary>
    /// The references written in <paramref name="text"/> that have no value, then those still there once it is
    /// resolved: nested in a value, part of a cycle, or past the depth or size limit.
    /// </summary>
    private static IEnumerable<string> FindInText(string? text, VariableScope scope)
    {
        var written = VariableResolver.FindVariables(text)
            .Select(m => m.Name)
            .Where(name => !VariableResolver.CanResolve(name, scope) || scope.TryGet(name, out var value) && value.Length == 0);
        var left = VariableResolver.FindVariables(VariableResolver.Resolve(text, scope)).Select(m => m.Name);
        return written.Concat(left);
    }
}
