using System.Runtime.Versioning;
using System.Text.Json;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Requests;
using Hermes.Core.Storage;

namespace Hermes.Core.Tests;

/// <summary>
/// Pins, character for character, what the storage and body-file describers say for each kind of failure, and whether
/// the file can be moved aside. The describers must give the same words whatever way they learn about the file.
/// </summary>
public sealed class DescriberWordingPinTests : IDisposable
{
    private const string Subject = "Collection \"Pets\"";
    private const string MoveAsideStep = "Reveal the file to repair it, or move it aside (it is renamed to .corrupt) so Hermes starts without it.";
    private const string RevealOnlyStep = "Reveal the file to repair it.";
    private const string LineStep = "Fix the line in the file and choose Check again, or delete the entry. Until then it stays in the file, and Hermes asks again at the next start.";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());
    private readonly HttpClientProvider _clients = new();

    public DescriberWordingPinTests() => Directory.CreateDirectory(_dir);

    private string FileWith(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void A_missing_file_says_it_or_its_folder_wasnt_found()
    {
        var path = Path.Combine(_dir, "missing.json");

        var error = StorageErrorDescriber.Describe(new FileNotFoundException("Could not find file"), path, Subject);

        Assert.Equal(StorageErrorKind.PathNotFound, error.Kind);
        Assert.Equal("Collection \"Pets\" couldn't be loaded: it or its folder wasn't found.", error.Summary);
        Assert.Equal("Check that the folder still exists and that its drive is connected, then try again.", error.NextStep);
        Assert.Equal($"Location: {path}\nError: System.IO.FileNotFoundException: Could not find file\nHResult: 0x80070002", error.Details);
        Assert.Equal(path, error.Location);
        Assert.False(error.CanMoveAside);
    }

    [Fact]
    public void A_file_that_is_not_json_says_so_with_its_position_and_can_be_moved_aside()
    {
        var path = Path.Combine(_dir, "bad.json");

        var error = StorageErrorDescriber.Describe(new JsonException("raw", null, 0, 3), path, Subject,
            file: new JsonFileState(Exists: true, ParsesAsJson: false));

        Assert.Equal(StorageErrorKind.InvalidJson, error.Kind);
        Assert.Equal("Collection \"Pets\" couldn't be loaded: it isn't valid JSON (line 1, column 4).", error.Summary);
        Assert.Equal(MoveAsideStep, error.NextStep);
        Assert.Equal($"Location: {path}\nError: System.Text.Json.JsonException: raw", error.Details);
        Assert.Equal(path, error.Location);
        Assert.True(error.CanMoveAside);
    }

    [Fact]
    public void A_file_of_valid_json_in_the_wrong_form_says_so_and_can_be_moved_aside()
    {
        var path = Path.Combine(_dir, "shape.json");

        var error = StorageErrorDescriber.Describe(new JsonException("raw", "$.id", 1, 5), path, Subject,
            file: new JsonFileState(Exists: true, ParsesAsJson: true));

        Assert.Equal("Collection \"Pets\" couldn't be loaded: it is valid JSON but not in the form Hermes expects (line 2, column 6).", error.Summary);
        Assert.Equal(MoveAsideStep, error.NextStep);
        Assert.Equal($"Location: {path}\nError: System.Text.Json.JsonException: raw", error.Details);
        Assert.True(error.CanMoveAside);
    }

    [Fact]
    public void A_file_with_comments_and_trailing_commas_is_still_valid_json_in_the_wrong_form()
    {
        var path = Path.Combine(_dir, "comments.json");
        Assert.True(JsonFileState.IsWellFormed("// note\n{ \"name\": 1, }"u8.ToArray()));

        var error = StorageErrorDescriber.Describe(new JsonException("raw", null, 1, 0), path, Subject,
            file: new JsonFileState(Exists: true, ParsesAsJson: true));

        Assert.StartsWith("Collection \"Pets\" couldn't be loaded: it is valid JSON but not in the form Hermes expects", error.Summary);
        Assert.True(error.CanMoveAside);
    }

    [Fact]
    public void A_json_error_for_a_file_that_is_gone_falls_back_to_the_syntax_wording_and_cannot_be_moved_aside()
    {
        var path = Path.Combine(_dir, "gone.json");

        var error = StorageErrorDescriber.Describe(new JsonException("raw", null, 0, 3), path, Subject,
            file: JsonFileState.Missing);

        Assert.Equal("Collection \"Pets\" couldn't be loaded: it isn't valid JSON (line 1, column 4).", error.Summary);
        Assert.Equal(RevealOnlyStep, error.NextStep);
        Assert.Equal($"Location: {path}\nError: System.Text.Json.JsonException: raw", error.Details);
        Assert.False(error.CanMoveAside);
    }

    [Fact]
    public void A_json_error_for_a_folder_falls_back_to_the_syntax_wording()
    {
        var error = StorageErrorDescriber.Describe(new JsonException("raw", null, 0, 3), _dir, Subject,
            file: JsonFileStore.StateOf(_dir));

        Assert.Contains("isn't valid JSON", error.Summary);
        Assert.Equal(RevealOnlyStep, error.NextStep);
        Assert.False(error.CanMoveAside);
    }

    [Fact]
    public void Permission_problems_name_the_file_and_what_Hermes_was_doing()
    {
        var path = Path.Combine(_dir, "a.json");

        var read = StorageErrorDescriber.Describe(new UnauthorizedAccessException("Access denied"), path, Subject);
        var write = StorageErrorDescriber.Describe(new UnauthorizedAccessException("Access denied"), path, Subject, StorageOperation.Write);

        Assert.Equal("Collection \"Pets\" couldn't be loaded: Hermes isn't allowed to read it.", read.Summary);
        Assert.Equal($"Check the permissions of the file \"{path}\", then try again.", read.NextStep);
        Assert.Equal($"Location: {path}\nError: System.UnauthorizedAccessException: Access denied\nHResult: 0x80070005", read.Details);
        Assert.False(read.CanMoveAside);
        Assert.Equal("Collection \"Pets\" couldn't be saved: Hermes isn't allowed to write to it.", write.Summary);
        Assert.Equal($"Check the permissions of the folder it is in and, if it exists, of the file \"{path}\", then try again.", write.NextStep);
    }

    [Fact]
    public void A_full_disk_a_file_in_use_and_anything_else_each_have_their_words()
    {
        var path = Path.Combine(_dir, "a.json");

        var full = StorageErrorDescriber.Describe(new IOException("No space left on device", unchecked((int)0x80070070)), path, Subject, StorageOperation.Write);
        var inUse = StorageErrorDescriber.Describe(new IOException("busy", unchecked((int)0x80070020)), path, Subject);
        var other = StorageErrorDescriber.Describe(new IOException("odd"), path, Subject);

        Assert.Equal("Collection \"Pets\" couldn't be saved: the disk is full.", full.Summary);
        Assert.Equal("Free up disk space, then try again.", full.NextStep);
        Assert.Equal($"Location: {path}\nError: System.IO.IOException: No space left on device\nHResult: 0x80070070", full.Details);
        Assert.Equal("Collection \"Pets\" couldn't be loaded: another program is using it.", inUse.Summary);
        Assert.Equal("Close the program that has it open (a sync or backup tool, or another Hermes window), then try again.", inUse.NextStep);
        Assert.Equal("Collection \"Pets\" couldn't be loaded: Hermes couldn't read it.", other.Summary);
        Assert.Equal("Try again. If it keeps happening, copy the details when you report it.", other.NextStep);
        Assert.All(new[] { full, inUse, other }, error => Assert.False(error.CanMoveAside));
    }

    [Fact]
    public void A_history_line_has_its_position_and_is_never_moved_aside()
    {
        var path = FileWith("history.jsonl", "x");
        var syntax = new UnreadableLine(3, System.Text.Encoding.UTF8.GetBytes("{\"statusCode\": 2"));
        var shape = new UnreadableLine(4, System.Text.Encoding.UTF8.GetBytes("{\"statusCode\": \"x\"}"));

        var cutShort = StorageErrorDescriber.DescribeLine(new JsonException("raw", null, 0, 16), path, "History", syntax);
        var wrongForm = StorageErrorDescriber.DescribeLine(new JsonException("raw", "$.statusCode", 1, 5), path, "History", shape);

        Assert.Equal("History has an entry that can't be read: line 3, column 17 isn't valid JSON, or was cut short.", cutShort.Summary);
        Assert.Equal(LineStep, cutShort.NextStep);
        Assert.Equal($"Location: {path}\nLine: 3, column 17\nError: System.Text.Json.JsonException: raw", cutShort.Details);
        Assert.False(cutShort.CanMoveAside);
        Assert.Same(syntax, cutShort.Line);
        Assert.Equal("History has an entry that can't be read: line 4, column 6 isn't in the form Hermes expects.", wrongForm.Summary);
        Assert.Equal($"Location: {path}\nLine: 4, column 6\nError: System.Text.Json.JsonException: raw", wrongForm.Details);
    }

    [Fact]
    public async Task A_missing_body_file_is_named_and_can_be_chosen_again()
    {
        var path = Path.Combine(_dir, "gone", "payload.bin");

        var failure = await SendBinary(path);

        AssertBodyFileFailure(failure, path, $"{path} doesn't exist.");
        Assert.EndsWith("NotFoundException", Assert.Single(failure.Details, detail => detail.Label == "Error").Value);
    }

    [Fact]
    public async Task A_body_path_that_is_a_folder_says_it_is_a_folder()
    {
        var failure = await SendBinary(_dir);

        AssertBodyFileFailure(failure, _dir, $"{_dir} is a folder, not a file.");
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_body_file_without_permission_names_the_permission()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "File permissions are set with Unix modes here.");
        var path = FileWith("secret.bin", "x");
        File.SetUnixFileMode(path, UnixFileMode.None);
        try
        {
            Assert.SkipWhen(CanReadAnyway(path), "Running with rights that ignore file permissions (root).");

            var failure = await SendBinary(path);

            AssertBodyFileFailure(failure, path, $"You don't have permission to read {path}.");
            Assert.StartsWith("UnauthorizedAccessException", Assert.Single(failure.Details, detail => detail.Label == "Error").Value);
        }
        finally
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    public void Dispose()
    {
        _clients.Dispose();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private async Task<RequestFailure> SendBinary(string path)
    {
        var request = new HttpRequestModel { Method = "POST", Url = "http://127.0.0.1:1/", Body = { Mode = BodyMode.Binary, BinaryFilePath = path } };
        var result = await new RequestExecutor(_clients).ExecuteAsync(RequestPreparer.Prepare(request, RequestContext.Empty), TestContext.Current.CancellationToken);
        Assert.Null(result.Response);
        return Assert.IsType<RequestFailure>(result.Failure);
    }

    private static void AssertBodyFileFailure(RequestFailure failure, string path, string facts)
    {
        Assert.Equal(RequestFailureKind.BodyFileUnreadable, failure.Kind);
        Assert.Equal("Body file can't be read", failure.Headline);
        Assert.Equal(facts, failure.Facts);
        Assert.Equal(path, failure.Subject);
        Assert.True(failure.NothingWasSent);
        Assert.Equal([RequestFailureAction.ChooseFile], failure.Actions);
        Assert.Equal(["Error"], failure.Details.Select(detail => detail.Label));
        Assert.DoesNotContain(nameof(BodyFileException), Assert.Single(failure.Details).Value);
        Assert.Contains(path, failure.OriginalMessage);
    }

    private static bool CanReadAnyway(string file)
    {
        try
        {
            File.ReadAllBytes(file);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
