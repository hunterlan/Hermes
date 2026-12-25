using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Hermes.Core.Storage;

public static class JsonFileStore
{
    private static readonly JsonWriterOptions SingleLine = new() { Indented = false };

    // Some editors put it at the start of a file they save.
    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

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

    /// <summary>
    /// What <see cref="StorageErrorDescriber"/> needs to know about <paramref name="path"/> after reading it failed with
    /// <paramref name="exception"/>: null unless the failure was a <see cref="JsonException"/>, so the file is only
    /// looked at again when its content is the problem.
    /// </summary>
    public static JsonFileState? StateAfter(Exception exception, string path) =>
        exception is JsonException ? StateOf(path) : null;

    /// <summary>
    /// Whether <paramref name="path"/> exists and holds well-formed JSON. It runs inside error handling, so a file that
    /// can't be read a second time just counts as "not JSON" and never throws.
    /// </summary>
    public static JsonFileState StateOf(string path)
    {
        if (!File.Exists(path))
        {
            return JsonFileState.Missing;
        }

        try
        {
            return new JsonFileState(Exists: true, ParsesAsJson: JsonFileState.IsWellFormed(File.ReadAllBytes(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            return new JsonFileState(Exists: true, ParsesAsJson: false);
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
    /// Reads every line of a JSON Lines file that isn't blank; none when the file doesn't exist. A line that can't be
    /// read comes with a problem naming <paramref name="subject"/>. Lines are split as bytes, not as text, because one
    /// cut short inside a character couldn't be written back unchanged from text.
    /// </summary>
    public static List<JsonLine<T>> ReadLines<T>(string path, JsonTypeInfo<T> typeInfo, string subject) where T : class
    {
        var lines = new List<JsonLine<T>>();
        if (!File.Exists(path))
        {
            return lines;
        }

        ReadOnlyMemory<byte> rest = File.ReadAllBytes(path);
        if (rest.Span.StartsWith(Utf8Bom))
        {
            rest = rest[Utf8Bom.Length..];
        }

        for (var number = 1; !rest.IsEmpty; number++)
        {
            var length = rest.Span.IndexOf((byte)'\n');
            var text = length < 0 ? rest : rest[..length];
            rest = length < 0 ? default : rest[(length + 1)..];
            if (!text.Span.Trim(" \t\r"u8).IsEmpty)
            {
                lines.Add(ReadLine(text, number, path, typeInfo, subject));
            }
        }
        return lines;
    }

    private static JsonLine<T> ReadLine<T>(ReadOnlyMemory<byte> text, int number, string path, JsonTypeInfo<T> typeInfo, string subject)
        where T : class
    {
        JsonException failure;
        try
        {
            if (JsonSerializer.Deserialize(text.Span, typeInfo) is { } value)
            {
                return new JsonLine<T>(number, text, value, null);
            }

            failure = new JsonException("The line holds no value.");
        }
        catch (NotSupportedException ex) when (IsMissingDiscriminator(ex))
        {
            failure = WrongShape(ex);
        }
        catch (JsonException ex)
        {
            failure = ex;
        }

        // The problem outlives the read, so it gets a copy of the line instead of keeping the whole file in memory.
        var line = new UnreadableLine(number, text.ToArray());
        return new JsonLine<T>(number, text, null, StorageErrorDescriber.DescribeLine(failure, path, subject, line));
    }

    /// <summary>Appends one value as a line, flushed to disk. A line cut short by a crash is reported on the next read.</summary>
    public static void AppendLine<T>(string path, T value, JsonTypeInfo<T> typeInfo)
    {
        PrivateFiles.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = PrivateFiles.Open(path, FileMode.Append, FileAccess.Write);
        WriteLine(stream, value, typeInfo);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Replaces a JSON Lines file atomically, like <see cref="Write{T}"/>, with lines read from it, as they are.</summary>
    public static void WriteLines(string path, IEnumerable<ReadOnlyMemory<byte>> lines) =>
        WriteAtomically(path, stream =>
        {
            foreach (var line in lines)
            {
                stream.WriteByte((byte)'\n');
                stream.Write(line.Span);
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
