using System.Text.Json;

namespace Hermes.Core.Problems;

/// <summary>Says where a syntax error in JSON is, for the sentence that reports it.</summary>
public static class JsonErrorPosition
{
    /// <summary>
    /// The position as <c> (line 3, column 7)</c> with a leading space, or null when the exception has none. 1-based,
    /// as editors show them. The column counts bytes, which is the same as characters for plain ASCII.
    /// </summary>
    public static string? Describe(JsonException exception) =>
        exception.LineNumber is { } line
            ? $" (line {line + 1}, column {(exception.BytePositionInLine ?? 0) + 1})"
            : null;
}
