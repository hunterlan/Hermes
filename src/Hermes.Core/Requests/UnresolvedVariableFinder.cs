using Hermes.Core.Models;
using Hermes.Core.Variables;

namespace Hermes.Core.Requests;

/// <summary>Finds the variables a request uses that have nothing to resolve to in its <see cref="RequestContext"/>.</summary>
public static class UnresolvedVariableFinder
{
    /// <summary>Variables used by the request that resolve to nothing; they would be sent as literal {{name}} text.</summary>
    public static IReadOnlyList<string> Find(HttpRequestModel model, RequestContext context)
    {
        var scope = context.BuildScope();
        IEnumerable<string?> texts =
        [
            model.Url,
            .. model.PathVariables.Select(p => p.Value),
            .. context.ResolveHeaders(model).HeadersToSend.SelectMany(h => new[] { h.Key, h.Value }),
            .. model.Body.Mode switch
            {
                BodyMode.Raw => [model.Body.Raw],
                BodyMode.FormData => model.Body.FormData.Where(f => f.Enabled).SelectMany(f => new[] { f.Key, f.Value }),
                BodyMode.UrlEncoded => model.Body.UrlEncoded.Where(f => f.Enabled).SelectMany(f => new[] { f.Key, f.Value }),
                _ => [],
            },
        ];
        return texts.SelectMany(text => FindInText(text, scope)).Distinct().ToList();
    }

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
