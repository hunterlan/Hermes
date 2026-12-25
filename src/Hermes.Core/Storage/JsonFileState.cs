using System.Text.Json;

namespace Hermes.Core.Storage;

/// <summary>
/// What is known about a file that failed to parse as JSON, collected by the code that read it
/// (<see cref="JsonFileStore.StateOf"/>), so that <see cref="StorageErrorDescriber"/> needn't touch the disk.
/// </summary>
/// <param name="Exists">The file was there when the failure was looked at. Only then can it be moved aside.</param>
/// <param name="ParsesAsJson">
/// The file is well-formed JSON, so the failure is about its form, not its syntax. False when it isn't, or couldn't be
/// read a second time.
/// </param>
public sealed record JsonFileState(bool Exists, bool ParsesAsJson)
{
    // The same leniency as Hermes's own reader (HermesJsonContext), so a hand-edited file with comments or trailing
    // commas isn't called broken because of them.
    private static readonly JsonDocumentOptions LenientJson = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>A file that isn't there (or is a folder): described by its syntax error, never moved aside.</summary>
    public static JsonFileState Missing { get; } = new(Exists: false, ParsesAsJson: false);

    /// <summary>
    /// Whether <paramref name="utf8"/> is well-formed JSON. System.Text.Json also throws JsonException for well-formed
    /// JSON of the wrong shape (a text where a number is expected, an unknown value), so a failed read says nothing
    /// about which of the two it is.
    /// </summary>
    public static bool IsWellFormed(ReadOnlyMemory<byte> utf8)
    {
        try
        {
            using var _ = JsonDocument.Parse(utf8, LenientJson);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
