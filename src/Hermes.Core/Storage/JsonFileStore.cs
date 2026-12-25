using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Hermes.Core.Storage;

public static class JsonFileStore
{
    private static readonly JsonWriterOptions SingleLine = new() { Indented = false };

    // Windows can't rename two files onto one target at once (access denied), so writers to a path take turns. A
    // fixed set of locks, picked by path, keeps memory flat however many files get written; paths sharing a lock
    // only wait for each other a little longer.
    private static readonly Lock[] WriteLocks = Enumerable.Range(0, 64).Select(_ => new Lock()).ToArray();

    // Another process (an antivirus scan, the search indexer) can hold the target open for a moment; replacing it
    // fails on Windows until it lets go, so the replace is retried for up to about half a second.
    private const int ReplaceAttempts = 10;
    private static readonly TimeSpan ReplaceRetryDelay = TimeSpan.FromMilliseconds(50);

    // The temp name of a write to a path is "{path}.{random}.tmp", where the random part is Path.GetRandomFileName's
    // "xxxxxxxx.xxx". Naming and recognising temps both live here, so they can't drift apart.
    private const string TempExtension = ".tmp";
    private const int RandomNameLength = 12;
    private const int RandomNameDotIndex = 8;
    private const int RandomNameSegmentLength = 1 + RandomNameLength;

    public static T? Read<T>(string path, JsonTypeInfo<T> typeInfo) where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = File.OpenRead(path);
        try
        {
            return JsonSerializer.Deserialize(stream, typeInfo);
        }
        catch (NotSupportedException ex) when (IsMissingDiscriminator(ex))
        {
            throw WrongShape(ex);
        }
    }

    // System.Text.Json reports a polymorphic node without its $kind as a NotSupportedException. In a file that parsed,
    // that is the wrong shape, the same as any other JsonException. Other NotSupportedExceptions (a type the serializer
    // context lacks) say nothing about the file, so they are not turned into one.
    private static bool IsMissingDiscriminator(NotSupportedException exception) =>
        exception.Message.Contains("type discriminator", StringComparison.Ordinal);

    private static JsonException WrongShape(NotSupportedException exception) => new(exception.Message, exception);

    /// <summary>
    /// Writes atomically: to a temp file of its own (so concurrent writers never share one), flushed to disk, then
    /// renamed over the target. A failed write leaves the target untouched and no temp file behind.
    /// </summary>
    public static void Write<T>(string path, T value, JsonTypeInfo<T> typeInfo) =>
        WriteAtomically(path, stream => JsonSerializer.Serialize(stream, value, typeInfo));

    // ---- JSON Lines: one value per line, so adding one doesn't rewrite the others ----

    /// <summary>
    /// Reads every line of a JSON Lines file. Lines that can't be read are skipped and described in
    /// <paramref name="errors"/>, naming <paramref name="subject"/>.
    /// </summary>
    public static List<T> ReadLines<T>(string path, JsonTypeInfo<T> typeInfo, ICollection<StorageError> errors, string subject) where T : class
    {
        var items = new List<T>();
        if (!File.Exists(path))
        {
            return items;
        }

        var number = 0;
        foreach (var line in File.ReadLines(path))
        {
            number++;
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                if (JsonSerializer.Deserialize(line, typeInfo) is { } item)
                {
                    items.Add(item);
                }
            }
            catch (NotSupportedException ex) when (IsMissingDiscriminator(ex))
            {
                errors.Add(StorageErrorDescriber.DescribeLine(WrongShape(ex), path, subject, number, line));
            }
            catch (JsonException ex)
            {
                errors.Add(StorageErrorDescriber.DescribeLine(ex, path, subject, number, line));
            }
        }
        return items;
    }

    /// <summary>Appends one value as a line, flushed to disk. A line cut short by a crash is skipped on the next read.</summary>
    public static void AppendLine<T>(string path, T value, JsonTypeInfo<T> typeInfo)
    {
        PrivateFiles.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = PrivateFiles.Open(path, FileMode.Append, FileAccess.Write);
        WriteLine(stream, value, typeInfo);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Replaces a JSON Lines file atomically, like <see cref="Write{T}"/>.</summary>
    public static void WriteLines<T>(string path, IEnumerable<T> values, JsonTypeInfo<T> typeInfo) =>
        WriteAtomically(path, stream =>
        {
            foreach (var value in values)
            {
                WriteLine(stream, value, typeInfo);
            }
        });

    private static void WriteLine<T>(Stream stream, T value, JsonTypeInfo<T> typeInfo)
    {
        // A leading newline ends a line a crash may have left unfinished, so the new value is never glued to it.
        stream.WriteByte((byte)'\n');
        using (var writer = new Utf8JsonWriter(stream, SingleLine))
        {
            JsonSerializer.Serialize(writer, value, typeInfo);
        }
    }

    private static void WriteAtomically(string path, Action<Stream> write)
    {
        lock (WriteLockFor(path))
        {
            PrivateFiles.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = TempFileFor(path);
            try
            {
                using (var stream = PrivateFiles.Open(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    write(stream);
                    stream.Flush(flushToDisk: true);
                }
                ReplaceWith(temp, path);
            }
            catch
            {
                TryDelete(temp);
                throw;
            }
        }
    }

    internal static string TempFileFor(string path) => $"{path}.{Path.GetRandomFileName()}{TempExtension}";

    /// <summary>
    /// The name of the file a temp from <see cref="TempFileFor"/> was made for, or null when the name isn't one of
    /// those temps. Takes a file name, not a path.
    /// </summary>
    internal static string? TargetOfTempFile(string fileName)
    {
        var targetLength = fileName.Length - RandomNameSegmentLength - TempExtension.Length;
        if (targetLength <= 0 || !fileName.EndsWith(TempExtension, StringComparison.Ordinal))
        {
            return null;
        }

        var random = fileName.AsSpan(targetLength + 1, RandomNameLength);
        if (fileName[targetLength] != '.' || random[RandomNameDotIndex] != '.')
        {
            return null;
        }

        for (var i = 0; i < random.Length; i++)
        {
            if (i != RandomNameDotIndex && !char.IsAsciiLetterLower(random[i]) && !char.IsAsciiDigit(random[i]))
            {
                return null;
            }
        }

        return fileName[..targetLength];
    }

    private static Lock WriteLockFor(string path) =>
        WriteLocks[(int)((uint)StringComparer.OrdinalIgnoreCase.GetHashCode(Path.GetFullPath(path)) % (uint)WriteLocks.Length)];

    /// <summary>
    /// Renames <paramref name="temp"/> over <paramref name="path"/>, retrying while another process holds the target.
    /// The retries sleep, so this (and every write through this class) must run off the UI thread: the app writes its
    /// files from a <see cref="BackgroundWriter"/> queue. It sleeps rather than awaiting a delay because it runs under
    /// the path's write lock, which an await can't be held across, and a queue thread has nothing else to do meanwhile.
    /// </summary>
    private static void ReplaceWith(string temp, string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && attempt < ReplaceAttempts)
            {
                Thread.Sleep(ReplaceRetryDelay);
            }
        }
    }

    // Cleanup after a failed write; the write's own error is the one worth reporting.
    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
