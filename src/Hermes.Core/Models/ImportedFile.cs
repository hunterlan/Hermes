using Hermes.Core.Variables;

namespace Hermes.Core.Models;

/// <summary>
/// Marks a file path that came from an import (Postman or cURL), so Hermes asks before uploading the file. A path the
/// user picks in the file dialog has no mark. Typing over a marked path keeps the mark, so the new path is asked
/// about too.
/// </summary>
/// <param name="ConfirmedPath">The full path the user agreed to upload; null until they have.</param>
public sealed record ImportedFile(string? ConfirmedPath = null)
{
    /// <summary>The full path that is read for <paramref name="path"/>; the text itself when it isn't a valid path.</summary>
    public static string FullPathOf(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return path;
        }
    }

    /// <summary>
    /// The path to point out next to a field that reads <paramref name="writtenPath"/>: null once it is confirmed. A
    /// path with variables is shown as written, since what it resolves to is only known when sending.
    /// </summary>
    public string? UnconfirmedPathOf(string writtenPath)
    {
        if (writtenPath.Length == 0)
        {
            return null;
        }

        var hasVariables = VariableResolver.FindVariables(writtenPath).Any();
        var shown = hasVariables ? writtenPath : FullPathOf(writtenPath);
        return ConfirmedPath is not null && (hasVariables || ConfirmedPath == shown) ? null : shown;
    }
}
