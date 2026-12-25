using Hermes.Core.Models.Auth;

namespace Hermes.Core.Auth;

public static class AuthFields
{
    /// <summary>
    /// The fields <paramref name="auth"/> sends given its type; none for no auth and for "inherit", nor for an API key
    /// without a name or an OAuth 2.0 auth without a token, which send nothing.
    /// </summary>
    public static SentAuthFields Sent(AuthConfig auth) =>
        auth.Type switch
        {
            AuthType.Basic => new SentAuthFields(Username: auth.Basic.Username, Password: auth.Basic.Password),
            AuthType.Bearer => new SentAuthFields(Token: auth.Bearer.Token),
            AuthType.ApiKey when !string.IsNullOrEmpty(auth.ApiKey.Key) =>
                new SentAuthFields(Key: auth.ApiKey.Key, Value: auth.ApiKey.Value),
            AuthType.OAuth2 when !string.IsNullOrWhiteSpace(auth.OAuth2.AccessToken) =>
                new SentAuthFields(Token: auth.OAuth2.AccessToken, HeaderPrefix: auth.OAuth2.HeaderPrefix),
            _ => new SentAuthFields(),
        };
}
