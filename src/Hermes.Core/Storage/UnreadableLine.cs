namespace Hermes.Core.Storage;

/// <summary>A line of a JSON Lines file that couldn't be read, as it was then.</summary>
/// <param name="Number">The line number, counted from 1. It changes when lines before it are removed.</param>
/// <param name="Text">The bytes of the line, to find it again.</param>
public sealed record UnreadableLine(int Number, ReadOnlyMemory<byte> Text)
{
    public bool HasText(ReadOnlyMemory<byte> text) => Text.Span.SequenceEqual(text.Span);
}
