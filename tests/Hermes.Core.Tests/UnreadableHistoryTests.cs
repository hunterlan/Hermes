using Hermes.Core.Models;
using Hermes.Core.Storage;
using Hermes.TestSupport;

namespace Hermes.Core.Tests;

/// <summary>A history line that can't be read belongs to the user: only they fix or delete it.</summary>
public sealed class UnreadableHistoryTests : IDisposable
{
    private const int MaxEntriesPerDay = 500;
    private const string CutShort = "{\"statusCode\": 2";
    private const string UnknownMode = "{\"statusCode\":201,\"request\":{\"body\":{\"mode\":\"fromTheFuture\"}}}";

    private static readonly DateOnly Today = new(2026, 6, 15);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-history-tests-" + Guid.NewGuid());
    private readonly HistoryStore _store;

    public UnreadableHistoryTests() => _store = new HistoryStore(_dir, TestClock.NoonOn(Today));

    private string DayFile => Path.Combine(_dir, "2026-06-15.jsonl");

    private HistoryEntry Append(int statusCode)
    {
        var entry = new HistoryEntry { StatusCode = statusCode, Timestamp = TestClock.NoonLocal(Today) };
        _store.Append(entry);
        return entry;
    }

    private void AppendRaw(string line) => File.AppendAllText(DayFile, "\n" + line);

    private List<StorageError> Problems()
    {
        var problems = new List<StorageError>();
        _store.Load(problems);
        return problems;
    }

    private string[] Lines() => File.ReadAllLines(DayFile).Where(line => line.Length > 0).ToArray();

    private int?[] StatusCodes() => _store.Load([]).Select(entry => entry.StatusCode).Order().ToArray();

    [Theory]
    [InlineData(CutShort, "isn't valid JSON, or was cut short")]
    [InlineData(UnknownMode, "isn't in the form Hermes expects")]
    [InlineData("null", "isn't in the form Hermes expects")]
    public void Loading_reports_an_unreadable_line_every_time_and_leaves_the_file_alone(string line, string reason)
    {
        Append(200);
        AppendRaw(line);
        Append(404);
        var before = File.ReadAllBytes(DayFile);

        for (var start = 0; start < 2; start++)
        {
            var problem = Assert.Single(Problems());
            Assert.Contains("line 3", problem.Summary);
            Assert.Contains(reason, problem.Summary);
            Assert.Equal(3, problem.Line?.Number);
            Assert.Equal([200, 404], StatusCodes());
        }

        Assert.Equal(before, File.ReadAllBytes(DayFile));
    }

    [Fact]
    public void Deleting_another_entry_keeps_unreadable_lines_byte_for_byte()
    {
        var entry = Append(200);
        // Cut short in the middle of an "é", so it isn't even valid text.
        byte[] cutInsideCharacter = [(byte)'\n', .. "{\"request\":{\"name\":\"caf"u8, 0xC3];
        using (var stream = new FileStream(DayFile, FileMode.Append))
        {
            stream.Write(cutInsideCharacter);
        }

        Append(404);

        _store.Delete(entry);

        Assert.Equal([404], StatusCodes());
        Assert.True(File.ReadAllBytes(DayFile).AsSpan().StartsWith(cutInsideCharacter));
    }

    [Fact]
    public void Trimming_a_busy_day_keeps_unreadable_lines_and_the_newest_entries()
    {
        Append(0);
        AppendRaw(CutShort);
        for (var number = 1; number <= MaxEntriesPerDay; number++)
        {
            Append(number);
        }

        Assert.Single(Problems());

        Assert.Contains(CutShort, Lines());
        Assert.Equal(MaxEntriesPerDay + 1, Lines().Length);
        Assert.DoesNotContain(0, StatusCodes());
    }

    [Fact]
    public void Deleting_an_unreadable_line_removes_only_that_line()
    {
        Append(200);
        AppendRaw(CutShort);
        AppendRaw(UnknownMode);
        Append(404);
        var kept = Lines().Where(line => line != CutShort).ToArray();

        _store.DeleteUnreadable([Problems()[0]]);

        Assert.Equal(kept, Lines());
        Assert.Equal([200, 404], StatusCodes());
    }

    [Fact]
    public void One_of_two_equal_lines_can_be_deleted()
    {
        AppendRawToNewFile(CutShort);
        AppendRaw(CutShort);

        _store.DeleteUnreadable([Problems()[1]]);
        Assert.Equal([CutShort], Lines());

        _store.DeleteUnreadable(Problems());
        Assert.Empty(Lines());
    }

    [Fact]
    public void All_unreadable_lines_of_several_days_can_be_deleted_at_once()
    {
        Append(200);
        AppendRaw(CutShort);
        AppendRaw(UnknownMode);
        var yesterday = Path.Combine(_dir, "2026-06-14.jsonl");
        File.WriteAllText(yesterday, CutShort);

        _store.DeleteUnreadable(Problems());

        Assert.Empty(Problems());
        Assert.Equal([200], StatusCodes());
        Assert.Empty(File.ReadAllText(yesterday));
    }

    [Fact]
    public void A_line_fixed_after_it_was_reported_is_not_deleted()
    {
        Append(200);
        AppendRaw(CutShort);
        var reported = Problems();
        File.WriteAllText(DayFile, File.ReadAllText(DayFile).Replace(CutShort, "{\"statusCode\": 201}"));

        _store.DeleteUnreadable(reported);

        Assert.Equal([200, 201], StatusCodes());
    }

    [Fact]
    public void Checking_a_file_returns_the_entries_and_problems_it_has_now()
    {
        Append(200);
        AppendRaw(CutShort);
        AppendRaw(UnknownMode);

        // As some editors save it: with a byte order mark and Windows line ends.
        File.WriteAllText(DayFile, File.ReadAllText(DayFile).Trim().Replace(CutShort, "{\"statusCode\": 201}").Replace("\n", "\r\n"),
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        var check = _store.Check(DayFile);

        Assert.Equal([200, 201], check.Entries.Select(entry => entry.StatusCode));
        Assert.Equal(3, Assert.Single(check.Problems).Line?.Number);
    }

    [Fact]
    public void Clear_and_retention_remove_a_file_with_unreadable_lines()
    {
        AppendRawToNewFile(CutShort);
        _store.Clear();
        Assert.False(File.Exists(DayFile));

        AppendRawToNewFile(CutShort);
        new HistoryStore(_dir, TestClock.NoonOn(Today.AddDays(1))).Prune(1);
        Assert.False(File.Exists(DayFile));
    }

    private void AppendRawToNewFile(string line)
    {
        Directory.CreateDirectory(_dir);
        AppendRaw(line);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }
}
