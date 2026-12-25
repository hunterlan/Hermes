using System.Globalization;
using Hermes.Core.Models;
using Hermes.Core.Serialization;

namespace Hermes.Core.Storage;

/// <summary>
/// Request history as one JSON Lines file per day (<c>yyyy-MM-dd.jsonl</c>), stored as given: callers strip
/// credentials before appending.
/// </summary>
public sealed class HistoryStore(string directory, TimeProvider? timeProvider = null)
{
    private const int MaxEntriesPerDay = 500;
    private const int MaxDaysAwayAfterTimeZoneChange = 2;
    private const string FileExtension = ".jsonl";
    private const string DayFormat = "yyyy-MM-dd";

    private readonly Lock _lock = new();
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// All stored entries, newest first. Lines and files that can't be read are described in <paramref name="errors"/>
    /// and stay as they are, until the user fixes them or has them deleted (<see cref="DeleteUnreadable"/>).
    /// Doesn't remove expired days; see <see cref="Prune"/>.
    /// </summary>
    public List<HistoryEntry> Load(ICollection<StorageError> errors)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var result = new List<HistoryEntry>();
        lock (_lock)
        {
            List<string> files;
            try
            {
                files = DayFiles().ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add(StorageErrorDescriber.Describe(ex, directory, $"History folder \"{directory}\"", target: StorageTarget.Folder));
                return [];
            }
            foreach (var file in files)
            {
                try
                {
                    var lines = ReadLines(file);
                    foreach (var problem in ProblemsIn(lines))
                    {
                        errors.Add(problem);
                    }
                    // Appends don't trim, so a busy day is cut back to its newest entries here.
                    var excess = EntriesIn(lines).Count - MaxEntriesPerDay;
                    if (excess > 0)
                    {
                        var oldest = lines.Where(line => line.Value is not null).Take(excess).ToHashSet();
                        lines.RemoveAll(oldest.Contains);
                        WriteLines(file, lines);
                    }

                    result.AddRange(EntriesIn(lines));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    errors.Add(StorageErrorDescriber.Describe(ex, file, SubjectFor(file)));
                }
            }
        }
        return result.OrderByDescending(h => h.Timestamp).ToList();
    }

    /// <summary>
    /// Deletes the files of days older than the last <paramref name="retentionDays"/> days (today included). Does
    /// nothing for <see cref="HistoryRetention.KeepForever"/>.
    /// </summary>
    public void Prune(int retentionDays)
    {
        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        if (HistoryRetention.OldestKeptDay(retentionDays, today) is not { } oldestKeptDay || !Directory.Exists(directory))
        {
            return;
        }

        lock (_lock)
        {
            foreach (var file in DayFiles())
            {
                if (TryParseDay(file, out var day) && day < oldestKeptDay)
                {
                    File.Delete(file);
                }
            }
        }
    }

    public void Append(HistoryEntry entry)
    {
        lock (_lock)
        {
            JsonFileStore.AppendLine(FileFor(entry.Timestamp), entry, HermesJsonContext.Default.HistoryEntry);
        }
    }

    public void Delete(HistoryEntry entry)
    {
        lock (_lock)
        {
            // After a time zone change the entry can sit in the file of a neighbouring day, so look there too.
            foreach (var file in CandidateFilesFor(entry.Timestamp))
            {
                if (!File.Exists(file))
                {
                    continue;
                }

                var lines = ReadLines(file);
                if (lines.RemoveAll(line => line.Value?.Id == entry.Id) == 0)
                {
                    continue;
                }

                WriteLines(file, lines);
                return;
            }
        }
    }

    /// <summary>Reads one day's file again, after the user may have fixed it by hand. Changes nothing.</summary>
    public HistoryFileCheck Check(string file)
    {
        lock (_lock)
        {
            var lines = ReadLines(file);
            return new HistoryFileCheck(EntriesIn(lines), ProblemsIn(lines));
        }
    }

    /// <summary>
    /// Deletes the lines <paramref name="problems"/> are about, and no others. A line that has changed since it was
    /// reported stays: the user may have fixed it.
    /// </summary>
    public void DeleteUnreadable(IEnumerable<StorageError> problems)
    {
        lock (_lock)
        {
            foreach (var problemsOfFile in problems.Where(problem => problem.Line is not null).GroupBy(problem => problem.Location!))
            {
                var lines = ReadLines(problemsOfFile.Key);
                var removed = 0;
                foreach (var problem in problemsOfFile)
                {
                    // Lines with the same text can only be told apart by their number, and it doesn't matter which goes.
                    var index = lines.FindIndex(line => line.Value is null && problem.Line!.HasText(line.Text));
                    if (index >= 0)
                    {
                        lines.RemoveAt(index);
                        removed++;
                    }
                }

                if (removed > 0)
                {
                    WriteLines(problemsOfFile.Key, lines);
                }
            }
        }
    }

    /// <summary>
    /// Deletes every day file and the leftover temp files of day files. Other files and folders in the history folder
    /// are left alone, and the folder itself is removed only if nothing else is left in it.
    /// </summary>
    public void Clear()
    {
        lock (_lock)
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            var ownFiles = DayFiles().Concat(Directory.EnumerateFiles(directory).Where(IsTempOfDayFile)).ToList();
            foreach (var file in ownFiles)
            {
                File.Delete(file);
            }

            StorageFolders.DeleteIfEmpty(directory);
        }
    }

    /// <summary>The day files Hermes loads: <c>yyyy-MM-dd.jsonl</c> in the history folder, nothing else.</summary>
    private IEnumerable<string> DayFiles() =>
        Directory.EnumerateFiles(directory, "*" + FileExtension).Where(file => TryParseDay(file, out _));

    private static bool IsTempOfDayFile(string file) =>
        JsonFileStore.TargetOfTempFile(Path.GetFileName(file)) is { } target
        && target.EndsWith(FileExtension, StringComparison.Ordinal)
        && TryParseDay(target, out _);

    private static List<JsonLine<HistoryEntry>> ReadLines(string file) =>
        JsonFileStore.ReadLines(file, HermesJsonContext.Default.HistoryEntry, SubjectFor(file));

    private static void WriteLines(string file, IEnumerable<JsonLine<HistoryEntry>> lines) =>
        JsonFileStore.WriteLines(file, lines.Select(line => line.Text));

    private static List<HistoryEntry> EntriesIn(IEnumerable<JsonLine<HistoryEntry>> lines) =>
        lines.Select(line => line.Value).OfType<HistoryEntry>().ToList();

    private static List<StorageError> ProblemsIn(IEnumerable<JsonLine<HistoryEntry>> lines) =>
        lines.Select(line => line.Problem).OfType<StorageError>().ToList();

    private static string SubjectFor(string file) => $"History of {Path.GetFileNameWithoutExtension(file)}";

    private static bool TryParseDay(string file, out DateOnly day) =>
        DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(file), DayFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out day);

    /// <summary>
    /// The file of the entry's day now, then the files of the days around it. Time zones are at most 26 hours apart,
    /// so the day the entry was saved under is never more than two days away.
    /// </summary>
    private IEnumerable<string> CandidateFilesFor(DateTimeOffset timestamp)
    {
        var expected = timestamp.LocalDateTime;
        yield return FileForDay(expected);
        for (var distance = 1; distance <= MaxDaysAwayAfterTimeZoneChange; distance++)
        {
            yield return FileForDay(expected.AddDays(-distance));
            yield return FileForDay(expected.AddDays(distance));
        }
    }

    private string FileForDay(DateTime day) =>
        Path.Combine(directory, day.ToString(DayFormat, CultureInfo.InvariantCulture) + FileExtension);

    private string FileFor(DateTimeOffset timestamp) => FileForDay(timestamp.LocalDateTime);
}
