using System.Text;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Variables;
using Hermes.Core.Web;

namespace Hermes.Core.Auth;

public static class AuthApplier
{
    /// <summary>Adds the auth header / query param to <paramref name="request"/>. Explicit user headers win.</summary>
    public static void Apply(AuthConfig auth, VariableScope scope, PreparedRequest request)
    {
        string R(string? s) => VariableResolver.Resolve(s, scope);
        string Credential(string? s) => VariableResolver.ResolveCredential(s, scope);

        var fields = AuthFields.Sent(auth);
        switch (auth.Type)
        {
            case AuthType.Basic:
                var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{R(fields.Username)}:{Credential(fields.Password)}"));
                AddHeader(request, "Authorization", "Basic " + credentials);
                break;

            case AuthType.Bearer:
                AddHeader(request, "Authorization", "Bearer " + Credential(fields.Token).Trim());
                break;

            case AuthType.ApiKey:
                var key = R(fields.Key);
                if (key.Length == 0)
                {
                    break;
                }

                if (auth.ApiKey.AddTo == ApiKeyLocation.Header)
                {
                    AddHeader(request, key, Credential(fields.Value));
                }
                else
                {
                    request.Url = UrlUtilities.AppendQueryParam(request.Url, key, Credential(fields.Value));
                }

                break;

            case AuthType.OAuth2:
                var token = Credential(fields.Token).Trim();
                if (token.Length == 0)
                {
                    break;
                }

                var prefix = R(fields.HeaderPrefix).Trim();
                AddHeader(request, "Authorization", prefix.Length == 0 ? token : $"{prefix} {token}");
                break;
        }
    }

    /// <summary>
    /// The header <see cref="Apply"/> adds for <paramref name="auth"/> unless the request already has one of that name,
    /// or null when it adds none (no auth, an API key sent in the query, an OAuth 2.0 auth without a token).
    /// </summary>
    public static string? HeaderName(AuthConfig auth, VariableScope scope)
    {
        string R(string s) => VariableResolver.Resolve(s, scope);

        return auth.Type switch
        {
            AuthType.Basic or AuthType.Bearer => "Authorization",
            AuthType.ApiKey when auth.ApiKey.AddTo == ApiKeyLocation.Header && R(auth.ApiKey.Key) is { Length: > 0 } key => key,
            AuthType.OAuth2 when R(auth.OAuth2.AccessToken).Trim().Length > 0 => "Authorization",
            _ => null,
        };
    }

    private static void AddHeader(PreparedRequest request, string name, string value)
    {
        if (request.Headers.Any(h => string.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        request.Headers.Add(new KeyValueItem(name, value));
    }
}
