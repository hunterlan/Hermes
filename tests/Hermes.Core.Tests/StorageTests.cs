using Hermes.Core.Models;
using Hermes.Core.Serialization;
using Hermes.Core.Storage;

namespace Hermes.Core.Tests;

public class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());

    [Fact]
    public void Only_one_instance_holds_a_data_folder()
    {
        using (var first = DataFolderLock.TryAcquire(_dir))
        {
            Assert.NotNull(first);
            Assert.Null(DataFolderLock.TryAcquire(_dir));
        }

        using var afterRelease = DataFolderLock.TryAcquire(_dir);
        Assert.NotNull(afterRelease);
    }

    [Fact]
    public void A_lock_file_that_cannot_be_opened_for_another_reason_is_not_taken_for_another_window()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows needs a privilege to create symbolic links.");
        Directory.CreateDirectory(_dir);
        // A link that points at itself: opening it fails with "too many levels of symbolic links", not "in use".
        File.CreateSymbolicLink(DataFolderLock.FileFor(_dir), DataFolderLock.FileFor(_dir));

        var failure = Assert.ThrowsAny<IOException>(() => DataFolderLock.TryAcquire(_dir));

        Assert.NotEqual(StorageErrorKind.FileInUse, StorageErrorDescriber.Classify(failure));
        var error = StorageErrorDescriber.Describe(failure, _dir, "Data folder", StorageOperation.Use,
            target: StorageTarget.Folder);
        Assert.DoesNotContain("another", error.Summary + error.NextStep, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_lock_held_by_another_process_is_reported_as_in_use()
    {
        // The same open the lock does, so what .NET throws for a held lock on this system is what Classify sees.
        Directory.CreateDirectory(_dir);
        using var holder = new FileStream(DataFolderLock.FileFor(_dir), FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None);

        var failure = Assert.ThrowsAny<IOException>(() =>
            new FileStream(DataFolderLock.FileFor(_dir), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));

        Assert.Equal(StorageErrorKind.FileInUse, StorageErrorDescriber.Classify(failure));
        Assert.Null(DataFolderLock.TryAcquire(_dir));
    }

    [Fact]
    public async Task A_save_waits_for_a_reader_that_briefly_holds_the_file()
    {
        var path = Path.Combine(_dir, "held.json");
        JsonFileStore.Write(path, new AppSettings { ShowTabs = false }, HermesJsonContext.Default.AppSettings);
        // Opened the way other programs usually read: the file can't be replaced until this lets go (on Windows).
        var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = Task.Run(async () =>
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            await holder.DisposeAsync();
        }, TestContext.Current.CancellationToken);

        JsonFileStore.Write(path, new AppSettings { ShowTabs = true }, HermesJsonContext.Default.AppSettings);
        await release;

        Assert.True(JsonFileStore.Read(path, HermesJsonContext.Default.AppSettings)!.ShowTabs);
    }

    [Fact]
    public void Saved_responses_keep_the_newest_and_drop_large_bodies()
    {
        var repo = new WorkspaceRepository(_dir);
        var id = Guid.NewGuid();
        for (var i = 0; i < WorkspaceRepository.MaxSavedResponses + 2; i++)
        {
            repo.SaveResponse(id, new SavedResponse { Response = new ResponseModel { StatusCode = 200 + i, Body = [1, 2, 3] }, SentRequest = $"GET /{i}" });
        }

        repo.SaveResponse(id, new SavedResponse { Response = new ResponseModel { StatusCode = 500, Body = new byte[WorkspaceRepository.MaxSavedBodyBytes + 1] } });

        var loaded = new WorkspaceRepository(_dir).LoadResponses(id).Items;

        Assert.Equal(WorkspaceRepository.MaxSavedResponses, loaded.Count);
        Assert.Equal(500, loaded[0].Response.StatusCode);
        Assert.True(loaded[0].BodyOmitted);
        Assert.Empty(loaded[0].Response.Body);
        Assert.Equal(200 + WorkspaceRepository.MaxSavedResponses + 1, loaded[1].Response.StatusCode);
        Assert.Equal([1, 2, 3], loaded[1].Response.Body);

        repo.DeleteResponses(id);
        Assert.Empty(repo.LoadResponses(id).Items);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(WorkspaceRepository.MaxSavedBodyBytes + 1)]
    public void A_saved_response_keeps_that_its_body_was_truncated(long bodySize)
    {
        var id = Guid.NewGuid();
        new WorkspaceRepository(_dir).SaveResponse(id, new SavedResponse
        {
            Response = new ResponseModel { Body = new byte[bodySize], IsBodyTruncated = true, FullBodySize = 5_000_000_000 },
        });

        var loaded = Assert.Single(new WorkspaceRepository(_dir).LoadResponses(id).Items).Response;

        Assert.True(loaded.IsBodyTruncated);
        Assert.Equal(5_000_000_000, loaded.FullBodySize);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(WorkspaceRepository.MaxSavedBodyBytes + 1)]
    public void A_saved_response_keeps_which_credentials_were_withheld(long bodySize)
    {
        var id = Guid.NewGuid();
        var withheld = new WithheldHeader("X-Api-Key", "other.test");
        new WorkspaceRepository(_dir).SaveResponse(id, new SavedResponse
        {
            Response = new ResponseModel { Body = new byte[bodySize], WithheldHeaders = [withheld] },
        });

        var loaded = Assert.Single(new WorkspaceRepository(_dir).LoadResponses(id).Items).Response;

        Assert.Equal([withheld], loaded.WithheldHeaders);
    }

    [Fact]
    public void Files_from_before_the_response_size_limit_still_load()
    {
        var id = Guid.NewGuid();
        var folder = Directory.CreateDirectory(new WorkspaceRepository(_dir).ResponsesFolder(id)).FullName;
        File.WriteAllText(Path.Combine(folder, "0000000000000000001.json"), """{"response":{"statusCode":200,"body":"AQID"},"sentRequest":"GET /"}""");
        var settings = Path.Combine(_dir, "old-settings.json");
        File.WriteAllText(settings, """{"maxPrettyResponseSizeMb":9}""");

        var response = Assert.Single(new WorkspaceRepository(_dir).LoadResponses(id).Items).Response;

        Assert.Equal([1, 2, 3], response.Body);
        Assert.False(response.IsBodyTruncated);
        Assert.Null(response.FullBodySize);
        Assert.Null(response.WithheldHeaders);
        Assert.Equal(ResponseSizeLimit.DefaultMb, JsonFileStore.Read(settings, HermesJsonContext.Default.AppSettings)!.MaxResponseSizeMb);
    }

    [Fact]
    public void Deleting_saved_responses_leaves_other_files_in_the_folder()
    {
        var repo = new WorkspaceRepository(_dir);
        var id = Guid.NewGuid();
        repo.SaveResponse(id, new SavedResponse { Response = new ResponseModel { StatusCode = 200 } });
        File.WriteAllText(Path.Combine(repo.ResponsesFolder(id), "notes.txt"), "mine");

        repo.DeleteResponses(id);

        Assert.Empty(repo.LoadResponses(id).Items);
        Assert.Equal(["notes.txt"], Directory.GetFiles(repo.ResponsesFolder(id)).Select(Path.GetFileName));
    }

    [Fact]
    public void Clearing_history_leaves_other_files_and_folders_in_the_history_folder()
    {
        var repo = new WorkspaceRepository(_dir);
        repo.AppendHistory(new HistoryEntry { StatusCode = 200 });
        var historyDir = Path.Combine(_dir, WorkspaceRepository.HistoryFolderName);
        File.WriteAllText(Path.Combine(historyDir, "notes.txt"), "mine");
        Directory.CreateDirectory(Path.Combine(historyDir, "archive"));
        File.WriteAllText(Path.Combine(historyDir, "archive", "2026-01-01.jsonl"), "");

        repo.ClearHistory();

        Assert.Empty(new WorkspaceRepository(_dir).LoadHistory());
        Assert.Equal(["archive", "notes.txt"], Directory.GetFileSystemEntries(historyDir).Select(Path.GetFileName).Order());
        Assert.True(File.Exists(Path.Combine(historyDir, "archive", "2026-01-01.jsonl")));
    }

    [Fact]
    public void Clearing_history_removes_its_own_temp_files_and_keeps_foreign_tmp_files()
    {
        var repo = new WorkspaceRepository(_dir);
        repo.AppendHistory(new HistoryEntry { StatusCode = 200 });
        var historyDir = Path.Combine(_dir, WorkspaceRepository.HistoryFolderName);
        var ownTemp = Path.Combine(historyDir, "2026-01-01.jsonl.a1b2c3d4.e5f.tmp");
        var foreignTemp = Path.Combine(historyDir, "notes.tmp");
        File.WriteAllText(ownTemp, "{}");
        File.WriteAllText(foreignTemp, "mine");

        repo.ClearHistory();

        Assert.False(File.Exists(ownTemp));
        Assert.True(File.Exists(foreignTemp));
    }

    [Fact]
    public void Deleting_saved_responses_removes_its_own_temp_files_and_keeps_foreign_tmp_files()
    {
        var repo = new WorkspaceRepository(_dir);
        var id = Guid.NewGuid();
        repo.SaveResponse(id, new SavedResponse { Response = new ResponseModel { StatusCode = 200 } });
        var folder = repo.ResponsesFolder(id);
        var ownTemp = Path.Combine(folder, "0000000000000000001.json.a1b2c3d4.e5f.tmp");
        var foreignTemp = Path.Combine(folder, "notes.tmp");
        File.WriteAllText(ownTemp, "{}");
        File.WriteAllText(foreignTemp, "mine");

        repo.DeleteResponses(id);

        Assert.False(File.Exists(ownTemp));
        Assert.True(File.Exists(foreignTemp));
    }

    [Fact]
    public void A_temp_name_leads_back_to_the_file_it_was_made_for()
    {
        var temp = JsonFileStore.TempFileFor(Path.Combine(_dir, "2026-01-01.jsonl"));

        Assert.Equal("2026-01-01.jsonl", JsonFileStore.TargetOfTempFile(Path.GetFileName(temp)));
        Assert.Null(JsonFileStore.TargetOfTempFile("notes.tmp"));
        Assert.Null(JsonFileStore.TargetOfTempFile("2026-01-01.jsonl"));
    }

    [Fact]
    public void Clearing_history_removes_the_folder_once_it_is_empty()
    {
        var repo = new WorkspaceRepository(_dir);
        repo.AppendHistory(new HistoryEntry { StatusCode = 200 });

        repo.ClearHistory();

        Assert.False(Directory.Exists(Path.Combine(_dir, WorkspaceRepository.HistoryFolderName)));
    }

    [Fact]
    public void Concurrent_writes_to_one_file_neither_fail_nor_leave_temp_files()
    {
        var path = Path.Combine(_dir, "session.json");

        Parallel.For(0, 200, i => JsonFileStore.Write(path, new SessionState { ActiveTabIndex = i }, HermesJsonContext.Default.SessionState));

        var stored = JsonFileStore.Read(path, HermesJsonContext.Default.SessionState);
        Assert.NotNull(stored);
        Assert.InRange(stored.ActiveTabIndex, 0, 199);
        Assert.Equal(["session.json"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    [Fact]
    public void An_unreadable_saved_response_is_reported_and_kept()
    {
        var repo = new WorkspaceRepository(_dir);
        var id = Guid.NewGuid();
        repo.SaveResponse(id, new SavedResponse { Timestamp = DateTimeOffset.Now.AddMinutes(-1), Response = new ResponseModel { StatusCode = 200 } });
        var corrupt = Directory.GetFiles(Path.Combine(_dir, "responses", id.ToString())).Single();
        File.WriteAllText(corrupt, "{ cut short");

        repo.SaveResponse(id, new SavedResponse { Response = new ResponseModel { StatusCode = 201 } });
        var loaded = repo.LoadResponses(id);

        Assert.Equal(201, Assert.Single(loaded.Items).Response.StatusCode);
        Assert.Equal(corrupt, Assert.Single(loaded.Errors).Location);
        Assert.Equal("{ cut short", File.ReadAllText(corrupt));
    }

    [Fact]
    public void History_lines_cut_short_are_skipped_and_later_entries_still_load()
    {
        var repo = new WorkspaceRepository(_dir);
        repo.AppendHistory(new HistoryEntry { StatusCode = 200 });
        var file = Directory.GetFiles(Path.Combine(_dir, "history")).Single();
        File.AppendAllText(file, "\n{\"statusCode\": 2");
        repo.AppendHistory(new HistoryEntry { StatusCode = 404 });

        var fresh = new WorkspaceRepository(_dir);
        Assert.Equal([404, 200], fresh.LoadHistory().Select(h => h.StatusCode));
        Assert.Single(fresh.LoadErrors);

        // Reported again: the damaged line stays until the user fixes or deletes it.
        var again = new WorkspaceRepository(_dir);
        Assert.Equal([404, 200], again.LoadHistory().Select(h => h.StatusCode));
        Assert.Single(again.LoadErrors);
    }

    [Fact]
    public async Task A_clear_queued_after_an_append_wins()
    {
        var repo = new WorkspaceRepository(_dir);
        var writer = new BackgroundWriter();
        var started = new ManualResetEventSlim();
        var release = new ManualResetEventSlim();
        writer.Enqueue(() => { started.Set(); release.Wait(); });
        writer.Enqueue(() => repo.AppendHistory(new HistoryEntry { StatusCode = 200 }));
        writer.Enqueue(repo.ClearHistory);

        started.Wait(TestContext.Current.CancellationToken);
        release.Set();
        await writer.FlushAsync();

        Assert.Empty(new WorkspaceRepository(_dir).LoadHistory());
    }

    [Fact]
    public async Task Background_write_failures_are_reported()
    {
        var writer = new BackgroundWriter();
        Exception? failure = null;
        writer.Failed += e => failure = e;

        writer.Enqueue(() => throw new IOException("disk full"));
        writer.Enqueue(() => { });
        await writer.FlushAsync();

        Assert.Equal("disk full", failure?.Message);
    }

    [Fact]
    public void Collections_environments_history_and_session_persist()
    {
        var repo = new WorkspaceRepository(_dir);
        var collection = new CollectionModel { Name = "C" };
        var folder = new FolderModel { Name = "F" };
        folder.Items.Add(new HttpRequestModel { Name = "R", Url = "http://x" });
        collection.Items.Add(folder);
        repo.SaveCollection(collection);
        repo.SaveEnvironment(new EnvironmentModel { Name = "E", Variables = [new Variable("a", "1")] });
        repo.AppendHistory(new HistoryEntry { Request = new HttpRequestModel { Url = "http://h" }, StatusCode = 200 });
        repo.SaveSession(new SessionState { ActiveTabIndex = 2 });

        var fresh = new WorkspaceRepository(_dir);
        var loaded = Assert.Single(fresh.LoadCollections());
        var loadedRequest = Assert.IsType<HttpRequestModel>(Assert.IsType<FolderModel>(loaded.Items[0]).Items[0]);
        Assert.Equal("http://x", loadedRequest.Url);
        Assert.Equal("1", Assert.Single(fresh.LoadEnvironments()).Variables[0].Value);
        Assert.Equal(200, Assert.Single(fresh.LoadHistory()).StatusCode);
        Assert.Equal(2, fresh.LoadSession().ActiveTabIndex);

        fresh.DeleteCollection(collection.Id);
        Assert.Empty(fresh.LoadCollections());
    }

    [Fact]
    public void Collection_and_folder_headers_and_skipped_names_persist()
    {
        var repo = new WorkspaceRepository(_dir);
        var collection = new CollectionModel { Name = "C", Headers = [new KeyValueItem("X-Collection", "{{c}}")] };
        var folder = new FolderModel { Name = "F", Headers = [new KeyValueItem("X-Folder", "f", enabled: false)] };
        folder.Items.Add(new HttpRequestModel { Name = "R", SkippedInheritedHeaders = ["X-Collection"] });
        collection.Items.Add(folder);
        repo.SaveCollection(collection);

        var loaded = Assert.Single(new WorkspaceRepository(_dir).LoadCollections());
        var loadedFolder = Assert.IsType<FolderModel>(loaded.Items[0]);
        var loadedRequest = Assert.IsType<HttpRequestModel>(loadedFolder.Items[0]);
        Assert.Equal(("X-Collection", "{{c}}"), (loaded.Headers[0].Key, loaded.Headers[0].Value));
        Assert.Equal(("X-Folder", false), (loadedFolder.Headers[0].Key, loadedFolder.Headers[0].Enabled));
        Assert.Equal(["X-Collection"], loadedRequest.SkippedInheritedHeaders);
    }

    [Fact]
    public void Collection_files_from_before_inherited_headers_load_with_empty_lists()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        File.WriteAllText(Path.Combine(_dir, "collections", "old.json"), """
            {
              "id": "7f8a3c2e-1b4d-4e5f-9a6b-0c1d2e3f4a5b",
              "name": "Old",
              "items": [
                {
                  "$kind": "folder",
                  "id": "1a2b3c4d-5e6f-4a7b-8c9d-0e1f2a3b4c5d",
                  "name": "F",
                  "items": [
                    {
                      "$kind": "request",
                      "id": "2b3c4d5e-6f7a-4b8c-9d0e-1f2a3b4c5d6e",
                      "name": "R",
                      "url": "http://x",
                      "headers": [ { "enabled": true, "key": "X-A", "value": "1" } ]
                    }
                  ]
                }
              ],
              "variables": []
            }
            """);

        var repo = new WorkspaceRepository(_dir);
        var loaded = Assert.Single(repo.LoadCollections());

        Assert.Empty(repo.LoadErrors);
        Assert.Empty(loaded.Headers);
        var folder = Assert.IsType<FolderModel>(loaded.Items[0]);
        Assert.Empty(folder.Headers);
        var request = Assert.IsType<HttpRequestModel>(folder.Items[0]);
        Assert.Empty(request.SkippedInheritedHeaders);
        Assert.Equal("X-A", Assert.Single(request.Headers).Key);
    }

    [Fact]
    public void Corrupt_files_are_reported_not_thrown()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        File.WriteAllText(Path.Combine(_dir, "collections", "bad.json"), "{ nope");
        var repo = new WorkspaceRepository(_dir);
        Assert.Empty(repo.LoadCollections());
        Assert.Single(repo.LoadErrors);
    }

    [Fact]
    public void A_session_from_before_the_response_pane_could_collapse_loads_expanded_at_half()
    {
        var repo = new WorkspaceRepository(_dir);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(repo.SessionFile, """
            { "tabs": [ { "kind": "Request", "entityId": "6f9619ff-8b86-d011-b42d-00c04fc964ff", "isPinned": true } ] }
            """);

        var tab = Assert.Single(repo.LoadSession().Tabs);

        Assert.True(tab.IsPinned);
        Assert.False(tab.IsResponseCollapsed);
        Assert.Equal(SessionTab.DefaultResponseSplitRatio, tab.ResponseSplitRatio);
        Assert.Equal(0.5, tab.SideBySideResponseSplitRatio);
    }

    [Fact]
    public void A_request_tab_keeps_its_collapsed_response_and_split_in_the_session()
    {
        var repo = new WorkspaceRepository(_dir);
        repo.SaveSession(new SessionState
        {
            Tabs = [new SessionTab { Kind = SessionTabKind.Request, IsResponseCollapsed = true, ResponseSplitRatio = 0.3, SideBySideResponseSplitRatio = 0.65 }],
        });

        var tab = Assert.Single(new WorkspaceRepository(_dir).LoadSession().Tabs);

        Assert.True(tab.IsResponseCollapsed);
        Assert.Equal(0.3, tab.ResponseSplitRatio);
        Assert.Equal(0.65, tab.SideBySideResponseSplitRatio);
    }

    [Fact]
    public void Duplicate_gives_new_ids()
    {
        var folder = new FolderModel { Items = [new HttpRequestModel()] };
        var copy = (FolderModel)ModelCloner.Duplicate(folder);
        Assert.NotEqual(folder.Id, copy.Id);
        Assert.NotEqual(folder.Items[0].Id, copy.Items[0].Id);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }
}
