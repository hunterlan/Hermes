using Hermes.Core.Models;
using Hermes.Core.Variables;

namespace Hermes.Core.Requests;

/// <summary>What to tell the user about the path of a file that came from an import.</summary>
public static class ImportedFilePaths
{
    /// <summary>
    /// The path to point out next to a field that reads <paramref name="writtenPath"/>: null once it is confirmed. A
    /// path with variables is shown as written, since what it resolves to is only known when sending.
    /// </summary>
    public static string? UnconfirmedPathOf(ImportedFile file, string writtenPath)
    {
        if (writtenPath.Length == 0)
        {
            return null;
        }

        var hasVariables = VariableResolver.FindVariables(writtenPath).Any();
        var shown = hasVariables ? writtenPath : ImportedFile.FullPathOf(writtenPath);
        return file.ConfirmedPath is not null && (hasVariables || file.ConfirmedPath == shown) ? null : shown;
    }
}
