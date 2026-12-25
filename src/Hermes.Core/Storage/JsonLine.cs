namespace Hermes.Core.Storage;

/// <summary>
/// One line of a JSON Lines file. Exactly one of <paramref name="Value"/> and <paramref name="Problem"/> is set.
/// </summary>
/// <param name="Number">The line number, counted from 1 like editors do.</param>
/// <param name="Text">The bytes of the line, to write it back unchanged.</param>
/// <param name="Value">What the line holds, or null when it can't be read.</param>
/// <param name="Problem">Why the line can't be read, or null when it can.</param>
public sealed record JsonLine<T>(int Number, ReadOnlyMemory<byte> Text, T? Value, StorageError? Problem) where T : class;
