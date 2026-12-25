namespace Hermes.Core.Models;

/// <summary>A credential header that was left out when a redirect was followed.</summary>
/// <param name="Name">The header's name, never its value.</param>
/// <param name="Host">The first address it wasn't sent to, with the port unless it is the scheme's default.</param>
public sealed record WithheldHeader(string Name, string Host);
