namespace Hermes.Core.Models;

/// <summary>A cookie a response set. A null in a saved file becomes an empty text.</summary>
public sealed class ResponseCookie
{
    public string Name { get; init => field = value ?? ""; } = "";
    public string Value { get; init => field = value ?? ""; } = "";
    public string Domain { get; init => field = value ?? ""; } = "";
    public string Path { get; init => field = value ?? ""; } = "";
    public DateTime? Expires { get; init; }
    public bool HttpOnly { get; init; }
    public bool Secure { get; init; }
}
