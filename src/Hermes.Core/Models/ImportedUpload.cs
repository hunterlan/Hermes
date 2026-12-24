namespace Hermes.Core.Models;

/// <summary>A file from an import that a request would upload and the user hasn't confirmed.</summary>
/// <param name="WrittenPath">The path as written on the request, variables unresolved.</param>
/// <param name="FullPath">The full path that would be read.</param>
public sealed record ImportedUpload(string WrittenPath, string FullPath);
