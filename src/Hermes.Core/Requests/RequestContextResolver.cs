using Hermes.Core.Auth;
using Hermes.Core.Headers;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Variables;

namespace Hermes.Core.Requests;

/// <summary>What a <see cref="RequestContext"/> adds to a request: its variables, auth and inherited headers.</summary>
public static class RequestContextResolver
{
    /// <summary>Precedence (lowest → highest): globals, collection, environment.</summary>
    public static VariableScope BuildScope(RequestContext context) =>
        new VariableScopeBuilder()
            .AddLayer(context.Globals?.Variables)
            .AddLayer(context.Collection?.Variables)
            .AddLayer(context.Environment?.Variables)
            .Build();

    public static EffectiveAuth ResolveAuth(RequestContext context, AuthConfig own) =>
        AuthResolver.Resolve(own, context.Folders, context.Collection);

    /// <summary>
    /// The request's headers merged with those of its folders and collection, as written (variables unresolved), with
    /// the header that would take the place of the auth header flagged. Builds the scope and resolves the auth itself.
    /// </summary>
    public static EffectiveHeaders ResolveHeaders(RequestContext context, HttpRequestModel request) =>
        ResolveHeaders(context, request, BuildScope(context), ResolveAuth(context, request.Auth));

    /// <summary>
    /// As <see cref="ResolveHeaders(RequestContext, HttpRequestModel)"/>, for a caller that already has the request's
    /// <paramref name="scope"/> and <paramref name="auth"/> (<see cref="BuildScope"/> and <see cref="ResolveAuth"/>).
    /// </summary>
    public static EffectiveHeaders ResolveHeaders(RequestContext context, HttpRequestModel request, VariableScope scope, EffectiveAuth auth) =>
        HeaderResolver.Resolve(request, context.Folders, context.Collection, AuthApplier.HeaderName(auth.Auth, scope));
}
