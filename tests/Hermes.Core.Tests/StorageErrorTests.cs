using System.Runtime.Versioning;
using System.Text.Json;
using Hermes.Core.Models;
using Hermes.Core.Storage;

namespace Hermes.Core.Tests;

public class StorageErrorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());

    private static void AssertPlainText(StorageError error)
    {
        foreach (var text in new[] { error.Summary, error.NextStep ?? "", error.Message })
        {
            Assert.DoesNotContain("BytePositionInLine", text);
            Assert.DoesNotContain("LineNumber", text);
            Assert.DoesNotContain("Exception", text);
            Assert.DoesNotContain("System.", text);
            Assert.DoesNotContain("$.", text);
        }
    }

    [Fact]
    public void A_truncated_collection_is_named_and_located_in_plain_words()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        var file = Path.Combine(_dir, "collections", $"{Guid.NewGuid()}.json");
        File.WriteAllText(file, "{\n  \"id\": \"7f8a3c2e-1b4d-4e5f-9a6b-0c1d2e3f4a5b\",\n  \"name\": \"Pets API\",\n  \"items\": [\n    { \"na");

        var repo = new WorkspaceRepository(_dir);
        Assert.Empty(repo.LoadCollections());

        var error = Assert.Single(repo.LoadErrors);
        Assert.StartsWith("Collection \"Pets API\" couldn't be loaded: it isn't valid JSON (line 5, column", error.Summary);
        Assert.Equal(StorageErrorKind.InvalidJson, error.Kind);
        Assert.Equal(file, error.Location);
        Assert.True(error.CanMoveAside);
        Assert.NotNull(error.NextStep);
        AssertPlainText(error);
        Assert.DoesNotContain("BytePositionInLine", error.Details);
        Assert.DoesNotContain("LineNumber", error.Details);
        Assert.DoesNotContain("HResult", error.Details);
        Assert.Contains("System.Text.Json.JsonException", error.Details);
    }

    [Fact]
    public void Details_do_not_repeat_a_location_the_summary_already_names()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "a.json");
        var inSummary = StorageErrorDescriber.Describe(new IOException("x"), file, $"File \"{file}\"");
        var notInSummary = StorageErrorDescriber.Describe(new IOException("x"), file, "Collection \"Pets\"");

        Assert.DoesNotContain("Location:", inSummary.Details);
        Assert.StartsWith($"Location: {file}", notInSummary.Details);
    }

    [Fact]
    public void A_permission_problem_names_the_file_for_a_file_and_the_folder_for_a_folder()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "a.json");
        File.WriteAllText(file, "{}");
        var denied = new UnauthorizedAccessException();

        var read = StorageErrorDescriber.Describe(denied, file, "Collection \"Pets\"");
        var write = StorageErrorDescriber.Describe(denied, file, "Collection \"Pets\"", StorageOperation.Write);
        var folder = StorageErrorDescriber.Describe(denied, _dir, "Data folder", StorageOperation.Use,
            target: StorageTarget.Folder);

        Assert.Equal($"Check the permissions of the file \"{file}\", then try again.", read.NextStep);
        Assert.Equal($"Check the permissions of the folder it is in and, if it exists, of the file \"{file}\", then try again.", write.NextStep);
        Assert.Equal($"Check the permissions of the folder \"{_dir}\" and of the folders above it, then try again.", folder.NextStep);
    }

    [Fact]
    public void The_wording_follows_what_the_caller_says_not_what_is_on_disk()
    {
        // Nothing exists at either path: a folder a parent hides from Hermes, and a file about to be created.
        var hiddenFolder = Path.Combine(_dir, "hidden");
        var newFile = Path.Combine(_dir, "new.json");
        var denied = new UnauthorizedAccessException();

        var folder = StorageErrorDescriber.Describe(denied, hiddenFolder, "Data folder", StorageOperation.Use,
            target: StorageTarget.Folder);
        var create = StorageErrorDescriber.Describe(denied, newFile, "Collection \"Pets\"", StorageOperation.Write);

        Assert.Equal($"Check the permissions of the folder \"{hiddenFolder}\" and of the folders above it, then try again.", folder.NextStep);
        Assert.StartsWith("Check the permissions of the folder it is in and, if it exists,", create.NextStep);
    }

    [Fact]
    public void A_startup_problem_names_the_path_once_and_its_next_step_does_not_repeat_it()
    {
        Directory.CreateDirectory(_dir);
        var error = StorageErrorDescriber.Describe(new UnauthorizedAccessException(), _dir, $"Data folder \"{_dir}\"",
            StorageOperation.Use, target: StorageTarget.Folder);

        Assert.Equal(1, CountOf(_dir, error.Summary));
        Assert.Equal("Check the permissions of that folder and of the folders above it, then try again.", error.NextStep);
        Assert.DoesNotContain(_dir, error.NextStep);
        Assert.DoesNotContain("Location:", error.Details);
    }

    [Fact]
    public void A_file_summary_that_names_the_path_gets_a_next_step_that_does_not()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "a.json");
        File.WriteAllText(file, "{}");

        var error = StorageErrorDescriber.Describe(new UnauthorizedAccessException(), file, $"File \"{file}\"");

        Assert.Equal("Check the permissions of that file, then try again.", error.NextStep);
    }

    private static int CountOf(string text, string within) => within.Split(text).Length - 1;

    [Fact]
    public void A_failed_action_replaces_the_wording_of_the_operation()
    {
        var error = StorageErrorDescriber.Describe(new UnauthorizedAccessException(), Path.Combine(_dir, "a.json"),
            "Collection \"Beta\"", StorageOperation.Write, "couldn't be renamed to \"Gamma\"");

        Assert.StartsWith("Collection \"Beta\" couldn't be renamed to \"Gamma\": Hermes isn't allowed to write to it.", error.Summary);
    }

    [Fact]
    public void A_damaged_line_lists_its_position_from_one_in_the_details_without_an_hresult()
    {
        var repo = new WorkspaceRepository(_dir);
        repo.AppendHistory(new HistoryEntry { StatusCode = 200 });
        File.AppendAllText(Directory.GetFiles(Path.Combine(_dir, "history")).Single(), "\n{\"statusCode\": 2");

        var fresh = new WorkspaceRepository(_dir);
        fresh.LoadHistory();
        var error = Assert.Single(fresh.LoadErrors);

        Assert.Contains("Line: 3, column", error.Details);
        Assert.DoesNotContain("LineNumber", error.Details);
        Assert.DoesNotContain("HResult", error.Details);
    }

    [Fact]
    public void A_file_of_the_wrong_shape_is_called_valid_json_in_the_wrong_form()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        var file = Path.Combine(_dir, "collections", $"{Guid.NewGuid()}.json");
        File.WriteAllText(file, "{\n  \"name\": \"Pets API\",\n  \"id\": \"not-a-guid\"\n}");

        var repo = new WorkspaceRepository(_dir);
        Assert.Empty(repo.LoadCollections());

        var error = Assert.Single(repo.LoadErrors);
        Assert.StartsWith("Collection \"Pets API\" couldn't be loaded: it is valid JSON but not in the form Hermes expects (line ", error.Summary);
        Assert.DoesNotContain("isn't valid JSON", error.Summary);
        Assert.True(error.CanMoveAside);
        Assert.Equal(file, error.Location);
        AssertPlainText(error);
    }

    [Fact]
    public void A_collection_file_without_a_name_is_reported_as_the_wrong_shape()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        var file = Path.Combine(_dir, "collections", $"{Guid.NewGuid()}.json");
        File.WriteAllText(file, "{\"foo\":1}");

        var repo = new WorkspaceRepository(_dir);
        Assert.Empty(repo.LoadCollections());

        var error = Assert.Single(repo.LoadErrors);
        Assert.StartsWith($"Collection file \"{Path.GetFileName(file)}\" couldn't be loaded: it is valid JSON but not in the form Hermes expects",
            error.Summary);
        Assert.Contains("name", error.Details);
        Assert.True(error.CanMoveAside);
        Assert.Equal(file, error.Location);
        AssertPlainText(error);
    }

    [Fact]
    public void A_collection_item_without_its_kind_is_reported_as_the_wrong_shape()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        var file = Path.Combine(_dir, "collections", "broken.json");
        File.WriteAllText(file,
            "{\n  \"id\": \"7f8a3c2e-1b4d-4e5f-9a6b-0c1d2e3f4a5b\",\n  \"name\": \"Broken\",\n  \"items\": [\n    { \"name\": \"x\" }\n  ]\n}");

        var repo = new WorkspaceRepository(_dir);
        Assert.Empty(repo.LoadCollections());

        var error = Assert.Single(repo.LoadErrors);
        Assert.Equal("Collection \"Broken\" couldn't be loaded: it is valid JSON but not in the form Hermes expects.", error.Summary);
        Assert.Equal(StorageErrorKind.InvalidJson, error.Kind);
        Assert.True(error.CanMoveAside);
        Assert.Equal(file, error.Location);
        Assert.DoesNotContain("LineNumber", error.Details);
        Assert.DoesNotContain("BytePositionInLine", error.Details);
        Assert.DoesNotContain("HResult", error.Details);
        Assert.Contains("$.items[0]", error.Details);
        AssertPlainText(error);
    }

    [Fact]
    public void A_serializer_setup_problem_is_not_turned_into_a_problem_with_the_file()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "ok.json");
        File.WriteAllText(file, "{}");
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
            Converters = { new UnsupportedConverter() },
        };
        var typeInfo = System.Text.Json.Serialization.Metadata.JsonTypeInfo.CreateJsonTypeInfo<Uri>(options);

        var thrown = Assert.Throws<NotSupportedException>(() => JsonFileStore.Read(file, typeInfo));
        Assert.Contains("This converter can't read anything.", thrown.Message);
    }

    [Fact]
    public void A_line_without_a_kind_is_described_not_thrown()
    {
        var path = Path.Combine(_dir, "lines.jsonl");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "{\"name\":\"x\"}\n");

        var line = Assert.Single(JsonFileStore.ReadLines(path, Hermes.Core.Serialization.HermesJson.CollectionNode, "History"));

        Assert.Null(line.Value);
        Assert.Contains("isn't in the form Hermes expects", line.Problem?.Summary);
    }

    [Fact]
    public void A_collection_read_with_a_null_name_loads_with_an_empty_name_and_can_be_cloned()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        File.WriteAllText(Path.Combine(_dir, "collections", $"{Guid.NewGuid()}.json"), "{\"name\":null}");

        var collection = Assert.Single(new WorkspaceRepository(_dir).LoadCollections());

        Assert.Equal("", Hermes.Core.Serialization.ModelCloner.Clone(collection).Name);
    }

    [Fact]
    public void A_collection_file_with_an_empty_name_still_loads()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        File.WriteAllText(Path.Combine(_dir, "collections", $"{Guid.NewGuid()}.json"), "{\"name\":\"\"}");

        var repo = new WorkspaceRepository(_dir);
        var collections = repo.LoadCollections();

        Assert.Empty(repo.LoadErrors);
        Assert.Equal("", Assert.Single(collections).Name);
    }

    [Fact]
    public void A_wrong_shape_file_with_comments_and_trailing_commas_is_still_valid_json()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        File.WriteAllText(Path.Combine(_dir, "collections", $"{Guid.NewGuid()}.json"),
            "{\n  // edited by hand\n  \"name\": \"Pets API\",\n  \"id\": \"not-a-guid\",\n}");

        var repo = new WorkspaceRepository(_dir);
        repo.LoadCollections();

        Assert.Contains("valid JSON but not in the form Hermes expects", Assert.Single(repo.LoadErrors).Summary);
    }

    [Fact]
    public void The_state_of_a_file_that_is_gone_or_a_folder_is_missing_and_never_throws()
    {
        Directory.CreateDirectory(_dir);
        var removed = Path.Combine(_dir, "gone.json");
        var exception = new JsonException("raw", null, 0, 3);

        var missing = StorageErrorDescriber.Describe(exception, removed, "Collection file \"gone.json\"",
            file: JsonFileStore.StateAfter(exception, removed));
        var directory = StorageErrorDescriber.Describe(exception, _dir, "Collection file \"x\"",
            file: JsonFileStore.StateAfter(exception, _dir));

        Assert.Contains("isn't valid JSON", missing.Summary);
        Assert.False(missing.CanMoveAside);
        Assert.Contains("isn't valid JSON", directory.Summary);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void The_state_of_a_file_that_cant_be_read_again_is_not_json()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "File permissions are set with Unix modes here.");
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "locked.json");
        File.WriteAllText(file, "{ \"name\": 1 }");
        File.SetUnixFileMode(file, UnixFileMode.None);
        try
        {
            Assert.SkipWhen(CanReadAnyway(file), "Running with rights that ignore file permissions (root).");

            var exception = new JsonException("raw", null, 0, 3);

            var error = StorageErrorDescriber.Describe(exception, file, "Collection file \"locked.json\"",
                file: JsonFileStore.StateAfter(exception, file));

            Assert.Contains("isn't valid JSON", error.Summary);
        }
        finally
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public void A_history_line_of_the_wrong_shape_is_not_called_a_syntax_error()
    {
        var repo = new WorkspaceRepository(_dir);
        repo.AppendHistory(new HistoryEntry { StatusCode = 200 });
        File.AppendAllText(Directory.GetFiles(Path.Combine(_dir, "history")).Single(), "\n{\"statusCode\": \"abc\"}");

        var fresh = new WorkspaceRepository(_dir);
        fresh.LoadHistory();

        var error = Assert.Single(fresh.LoadErrors);
        Assert.Contains("isn't in the form Hermes expects", error.Summary);
        AssertPlainText(error);
    }

    [Fact]
    public void A_truncated_environment_is_named()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "environments"));
        File.WriteAllText(Path.Combine(_dir, "environments", $"{Guid.NewGuid()}.json"), "{ \"name\": \"Staging\", \"variables\": [");

        var repo = new WorkspaceRepository(_dir);
        repo.LoadEnvironments();

        Assert.StartsWith("Environment \"Staging\" couldn't be loaded", Assert.Single(repo.LoadErrors).Summary);
    }

    [Fact]
    public void A_file_without_a_recoverable_name_is_named_by_its_file()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        File.WriteAllText(Path.Combine(_dir, "collections", "abc.json"), "{ nope");

        var repo = new WorkspaceRepository(_dir);
        repo.LoadCollections();

        Assert.StartsWith("Collection file \"abc.json\" couldn't be loaded: it isn't valid JSON (line 1, column 3)",
            Assert.Single(repo.LoadErrors).Summary);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void An_unreadable_collection_reports_missing_permission_with_a_next_step()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "File permissions are set with Unix modes here.");
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        var file = Path.Combine(_dir, "collections", "locked.json");
        File.WriteAllText(file, "{ \"name\": \"Locked\" }");
        File.SetUnixFileMode(file, UnixFileMode.None);
        try
        {
            Assert.SkipWhen(CanReadAnyway(file), "Running with rights that ignore file permissions (root).");

            var repo = new WorkspaceRepository(_dir);
            Assert.Empty(repo.LoadCollections());

            var error = Assert.Single(repo.LoadErrors);
            Assert.Equal(StorageErrorKind.PermissionDenied, error.Kind);
            Assert.StartsWith("Collection file \"locked.json\" couldn't be loaded: Hermes isn't allowed to read it.", error.Summary);
            Assert.Equal($"Check the permissions of the file \"{file}\", then try again.", error.NextStep);
            Assert.False(error.CanMoveAside);
            AssertPlainText(error);
            Assert.DoesNotContain("denied", error.Message);
            Assert.Contains("UnauthorizedAccessException", error.Details);
        }
        finally
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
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

    [Fact]
    public void A_damaged_history_line_is_described_with_its_position_and_not_offered_for_moving_aside()
    {
        var repo = new WorkspaceRepository(_dir);
        repo.AppendHistory(new HistoryEntry { StatusCode = 200 });
        File.AppendAllText(Directory.GetFiles(Path.Combine(_dir, "history")).Single(), "\n{\"statusCode\": 2");

        var fresh = new WorkspaceRepository(_dir);
        fresh.LoadHistory();
        var error = Assert.Single(fresh.LoadErrors);

        Assert.Contains("line 3", error.Summary);
        Assert.Contains("can't be read", error.Summary);
        Assert.Contains("Check again", error.NextStep);
        Assert.False(error.CanMoveAside);
        AssertPlainText(error);
    }

    [Theory]
    [InlineData(0x80070070, StorageErrorKind.DiskFull)]
    [InlineData(0x80070027, StorageErrorKind.DiskFull)]
    [InlineData(0x80070020, StorageErrorKind.FileInUse)]
    [InlineData(0x80070021, StorageErrorKind.FileInUse)]
    [InlineData(0x80070005, StorageErrorKind.PermissionDenied)]
    [InlineData(0x80070003, StorageErrorKind.PathNotFound)]
    [InlineData(0x80070002, StorageErrorKind.PathNotFound)]
    [InlineData(0x80131620, StorageErrorKind.Other)]
    public void IOExceptions_are_classified_by_their_windows_error_code(uint hResult, StorageErrorKind expected) =>
        Assert.Equal(expected, StorageErrorDescriber.Classify(new IOException("raw text", unchecked((int)hResult))));

    [Fact]
    public void Exception_types_are_classified()
    {
        Assert.Equal(StorageErrorKind.PermissionDenied, StorageErrorDescriber.Classify(new UnauthorizedAccessException()));
        Assert.Equal(StorageErrorKind.PathNotFound, StorageErrorDescriber.Classify(new DirectoryNotFoundException()));
        Assert.Equal(StorageErrorKind.PathNotFound, StorageErrorDescriber.Classify(new FileNotFoundException()));
        Assert.Equal(StorageErrorKind.InvalidJson, StorageErrorDescriber.Classify(new JsonException()));
        Assert.Equal(StorageErrorKind.Other, StorageErrorDescriber.Classify(new IOException("who knows")));
    }

    [Fact]
    public void Unix_errno_values_are_classified_on_unix()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix reports the errno as the HResult.");
        Assert.Equal(StorageErrorKind.DiskFull, StorageErrorDescriber.Classify(new IOException("raw", 28)));
        Assert.Equal(StorageErrorKind.PermissionDenied, StorageErrorDescriber.Classify(new IOException("raw", 13)));
        Assert.Equal(StorageErrorKind.PathNotFound, StorageErrorDescriber.Classify(new IOException("raw", 2)));
        Assert.Equal(StorageErrorKind.FileInUse, StorageErrorDescriber.Classify(new IOException("raw", 26)));
    }

    [Theory]
    [InlineData(0x80070070, "the disk is full.", "Free up disk space")]
    [InlineData(0x80070020, "another program is using it.", "Close the program")]
    [InlineData(0x80070005, "Hermes isn't allowed to write to it.", "Check the permissions")]
    [InlineData(0x80070003, "it or its folder wasn't found.", "Check that the folder still exists")]
    public void Each_io_failure_has_a_plain_sentence_and_a_next_step_and_keeps_the_raw_text(
        uint hResult, string reason, string nextStep)
    {
        var path = Path.Combine(_dir, "history", "2026-10-29.jsonl");
        var raw = new IOException("No space left on device : '" + path + "'", unchecked((int)hResult));

        var error = StorageErrorDescriber.Describe(raw, path, "History", StorageOperation.Write);

        Assert.StartsWith($"History couldn't be saved: ", error.Summary);
        Assert.Contains(reason, error.Summary);
        Assert.Contains(nextStep, error.NextStep);
        Assert.DoesNotContain("No space left", error.Message);
        Assert.Contains("No space left on device", error.Details);
        Assert.Equal(path, error.Location);
        AssertPlainText(error);
    }

    [Fact]
    public void The_data_folder_wording_says_it_can_t_be_used()
    {
        var error = StorageErrorDescriber.Describe(new UnauthorizedAccessException("Access to the path '/x' is denied."),
            "/x/data", "Data folder \"/x/data\"", StorageOperation.Use);

        Assert.Equal("Data folder \"/x/data\" can't be used: Hermes isn't allowed to use it.", error.Summary);
        Assert.DoesNotContain("Access to the path", error.Message);
    }

    [Fact]
    public void The_delete_wording_says_it_couldn_t_be_deleted()
    {
        var denied = StorageErrorDescriber.Describe(new UnauthorizedAccessException("Access to the path '/x/a.json' is denied."),
            "/x/a.json", "Collection \"Pets\"", StorageOperation.Delete);
        var other = StorageErrorDescriber.Describe(new IOException("odd"), "/x/a.json", "Collection \"Pets\"", StorageOperation.Delete);

        Assert.Equal("Collection \"Pets\" couldn't be deleted: Hermes isn't allowed to delete it.", denied.Summary);
        Assert.Equal("Collection \"Pets\" couldn't be deleted: Hermes couldn't delete it.", other.Summary);
        AssertPlainText(denied);
    }

    [Fact]
    public void A_corrupt_file_can_be_moved_aside_without_overwriting_an_earlier_one()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "bad.json");
        File.WriteAllText(file, "first");
        Assert.Equal(file + ".corrupt", CorruptFile.MoveAside(file));
        File.WriteAllText(file, "second");

        var second = CorruptFile.MoveAside(file);

        Assert.Equal(file + ".corrupt2", second);
        Assert.False(File.Exists(file));
        Assert.Equal("first", File.ReadAllText(file + ".corrupt"));
        Assert.Equal("second", File.ReadAllText(second));
    }

    [Fact]
    public void After_moving_a_corrupt_collection_aside_the_next_start_is_clean()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        File.WriteAllText(Path.Combine(_dir, "collections", "bad.json"), "{ \"name\": \"Pets\", ");
        var first = new WorkspaceRepository(_dir);
        first.LoadCollections();
        CorruptFile.MoveAside(Assert.Single(first.LoadErrors).Location!);

        var second = new WorkspaceRepository(_dir);
        Assert.Empty(second.LoadCollections());
        Assert.Empty(second.LoadErrors);
    }

    [Theory]
    [InlineData("collections")]
    [InlineData("environments")]
    [InlineData("history")]
    [UnsupportedOSPlatform("windows")]
    public void An_unlistable_data_subfolder_is_reported_and_loading_continues(string subfolder)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Folder permissions are set with Unix modes here.");
        var folder = Path.Combine(_dir, subfolder);
        Directory.CreateDirectory(folder);
        File.SetUnixFileMode(folder, UnixFileMode.None);
        try
        {
            Assert.SkipWhen(CanListAnyway(folder), "Running with rights that ignore folder permissions (root).");

            var repo = new WorkspaceRepository(_dir);
            Assert.Empty(repo.LoadCollections());
            Assert.Empty(repo.LoadEnvironments());
            Assert.Empty(repo.LoadHistory());

            var error = Assert.Single(repo.LoadErrors);
            Assert.Equal(StorageErrorKind.PermissionDenied, error.Kind);
            Assert.Contains($"folder \"{folder}\" couldn't be loaded", error.Summary);
            Assert.Equal(folder, error.Location);
            AssertPlainText(error);
        }
        finally
        {
            RestoreFolder(folder);
        }
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void The_startup_check_names_a_subfolder_that_cant_be_listed_and_says_the_data_stays()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Folder permissions are set with Unix modes here.");
        var folder = Path.Combine(_dir, "collections");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Path.Combine(_dir, "environments"));
        File.SetUnixFileMode(folder, UnixFileMode.None);
        try
        {
            Assert.SkipWhen(CanListAnyway(folder), "Running with rights that ignore folder permissions (root).");

            var error = DataFolderCheck.FindUnusableSubfolder(_dir)!;

            Assert.Equal(StorageErrorKind.PermissionDenied, error.Kind);
            Assert.Equal($"Collections folder \"{folder}\" can't be used: Hermes isn't allowed to use it.", error.Summary);
            Assert.Equal("Fix the folder's permissions and restart Hermes, or choose another data folder (your collections stay in this one).",
                error.NextStep);
            Assert.Equal(folder, error.Location);
            AssertPlainText(error);
        }
        finally
        {
            RestoreFolder(folder);
        }
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void The_startup_check_finds_a_subfolder_that_can_be_listed_but_not_written_to()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Folder permissions are set with Unix modes here.");
        var folder = Path.Combine(_dir, "history");
        Directory.CreateDirectory(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.SkipWhen(CanWriteAnyway(folder), "Running with rights that ignore folder permissions (root).");

            var error = DataFolderCheck.FindUnusableSubfolder(_dir)!;

            Assert.StartsWith("History folder", error.Summary);
            Assert.Contains("(your history stays in this one)", error.NextStep);
        }
        finally
        {
            RestoreFolder(folder);
        }
    }

    [Fact]
    public void The_startup_check_accepts_missing_and_usable_subfolders_and_leaves_no_probe_file_behind()
    {
        Assert.Null(DataFolderCheck.FindUnusableSubfolder(_dir));

        var folder = Path.Combine(_dir, "responses");
        Directory.CreateDirectory(folder);
        Assert.Null(DataFolderCheck.FindUnusableSubfolder(_dir));
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder));
    }

    private static bool CanListAnyway(string folder)
    {
        try
        {
            _ = Directory.EnumerateFileSystemEntries(folder).ToList();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool CanWriteAnyway(string folder)
    {
        var probe = Path.Combine(folder, "probe");
        try
        {
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    [UnsupportedOSPlatform("windows")]
    private static void RestoreFolder(string folder) =>
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            if (!OperatingSystem.IsWindows())
            {
                foreach (var file in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories))
                {
                    File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }
            }

            Directory.Delete(_dir, true);
        }
    }
}
