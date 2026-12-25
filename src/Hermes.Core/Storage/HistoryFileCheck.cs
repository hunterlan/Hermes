using Hermes.Core.Models;

namespace Hermes.Core.Storage;

/// <summary>What a history file holds now: the entries that can be read, and a problem for each line that can't.</summary>
public sealed record HistoryFileCheck(IReadOnlyList<HistoryEntry> Entries, IReadOnlyList<StorageError> Problems);
