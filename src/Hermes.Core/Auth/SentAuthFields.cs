namespace Hermes.Core.Auth;

/// <summary>
/// The fields of an auth that go into the request, as written (variables unresolved). <see cref="AuthApplier"/> reads
/// what it sends from here and the unresolved-variable check looks at <see cref="All"/>, so a field added to one can't
/// be missed by the other. Fields used only to fetch a token (client id, token URL, ...) are not part of it.
/// </summary>
/// <param name="Username">Basic only.</param>
/// <param name="Password">Basic only.</param>
/// <param name="Token">Bearer or OAuth 2.0.</param>
/// <param name="HeaderPrefix">OAuth 2.0 only.</param>
/// <param name="Key">API key only: the header or query parameter name.</param>
/// <param name="Value">API key only.</param>
public sealed record SentAuthFields(
    string? Username = null,
    string? Password = null,
    string? Token = null,
    string? HeaderPrefix = null,
    string? Key = null,
    string? Value = null)
{
    /// <summary>Every field the auth sends, in the order of the record.</summary>
    public IEnumerable<string> All => new[] { Username, Password, Token, HeaderPrefix, Key, Value }.OfType<string>();
}
