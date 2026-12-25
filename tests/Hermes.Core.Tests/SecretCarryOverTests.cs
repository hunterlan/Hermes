using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Hermes.Core.Secrets;
using Hermes.Core.Storage;

namespace Hermes.Core.Tests;

/// <summary>
/// Pins what happens to a data folder's secrets when Hermes opens the folder: which keychain entries are touched, in
/// which order, and when workspace.json is written. A change here makes existing users' secrets look lost.
/// </summary>
public class SecretCarryOverTests : IDisposable
{
    private static readonly IReadOnlyDictionary<string, string> Token = new Dictionary<string, string> { ["token"] = "s3cret" };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());
    private readonly Keychain _keychain = new();

    private string Folder(string name)
    {
        var folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    // The only line the tests above the helpers know about the class that creates the store.
    private SecretStore CreateStore(string folder)
    {
        _keychain.DataFolder = folder;
        return new SecretStoreFactory(HostPlatform.Linux, _keychain.Open).OpenKeychain(folder);
    }

    private static string PathKey(string folder) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder)))).ToLowerInvariant()[..12];

    private static JsonNode IdFile(string folder) => JsonNode.Parse(File.ReadAllText(WorkspaceIdentity.FileFor(folder)))!;

    private static string IdOf(string folder) => Guid.Parse(IdFile(folder)["id"]!.GetValue<string>()).ToString("N");

    [Fact]
    public void A_folder_without_an_id_takes_the_secrets_stored_under_its_path_and_records_the_id_in_between()
    {
        var folder = Folder("data");
        _keychain.Entries[PathKey(folder)] = Encoding.UTF8.GetBytes("""{"owner":{"token":"s3cret"}}""");

        var store = CreateStore(folder);

        var id = IdOf(folder);
        Assert.Equal(
        [
            $"open {id}", $"verify {id}", $"open {PathKey(folder)}", $"read {PathKey(folder)}",
            // The id is written after the secrets are under it, and the old entry is cleared after the id.
            $"write {id} idfile=none", $"clear {PathKey(folder)} idfile={id}",
        ], _keychain.Log);
        Assert.Equal(Encoding.UTF8.GetBytes("""{"owner":{"token":"s3cret"}}"""), _keychain.Entries[id]);
        Assert.Empty(_keychain.Entries[PathKey(folder)]);
        Assert.Equal(Path.GetFullPath(folder), IdFile(folder)["path"]!.GetValue<string>());
        Assert.True(store.IsProtected);
        Assert.Equal("s3cret", store.Get("owner")["token"]);
    }

    [Fact]
    public void A_folder_without_an_id_and_without_old_secrets_writes_only_the_id()
    {
        var folder = Folder("data");

        CreateStore(folder);

        var id = IdOf(folder);
        Assert.Equal(
            [$"open {id}", $"verify {id}", $"open {PathKey(folder)}", $"read {PathKey(folder)}"],
            _keychain.Log);
    }

    [Fact]
    public void A_folder_opened_again_in_the_same_place_touches_only_its_own_entry_and_leaves_the_id_file_alone()
    {
        var folder = Folder("data");
        CreateStore(folder).Set("owner", Token);
        var idFileBefore = File.ReadAllBytes(WorkspaceIdentity.FileFor(folder));
        _keychain.Log.Clear();

        var store = CreateStore(folder);

        var id = IdOf(folder);
        Assert.Equal([$"open {id}", $"verify {id}"], _keychain.Log);
        Assert.Equal(idFileBefore, File.ReadAllBytes(WorkspaceIdentity.FileFor(folder)));
        Assert.Equal("s3cret", store.Get("owner")["token"]);
    }

    [Fact]
    public void A_moved_folder_keeps_its_id_and_secrets_and_records_its_new_path()
    {
        var folder = Folder("data");
        CreateStore(folder).Set("owner", Token);
        var id = IdOf(folder);
        var moved = Path.Combine(_root, "moved");
        Directory.Move(folder, moved);
        _keychain.Log.Clear();

        var store = CreateStore(moved);

        Assert.Equal(id, IdOf(moved));
        Assert.Equal(Path.GetFullPath(moved), IdFile(moved)["path"]!.GetValue<string>());
        Assert.Equal([$"open {id}", $"verify {id}"], _keychain.Log);
        Assert.Equal("s3cret", store.Get("owner")["token"]);
    }

    [Fact]
    public void A_copied_folder_gets_its_own_id_and_a_copy_of_the_secrets_and_the_original_keeps_its_own()
    {
        var original = Folder("data");
        CreateStore(original).Set("owner", Token);
        var originalId = IdOf(original);
        var originalIdFile = File.ReadAllBytes(WorkspaceIdentity.FileFor(original));
        var copy = Folder("copy");
        File.Copy(WorkspaceIdentity.FileFor(original), WorkspaceIdentity.FileFor(copy));
        _keychain.Log.Clear();

        var store = CreateStore(copy);

        var copyId = IdOf(copy);
        Assert.NotEqual(originalId, copyId);
        Assert.Equal(
        [
            $"open {copyId}", $"verify {copyId}", $"open {originalId}", $"read {originalId}",
            // The copy still holds the original's id file until the secrets are under the new id.
            $"write {copyId} idfile={originalId}",
        ], _keychain.Log);
        Assert.Equal("s3cret", store.Get("owner")["token"]);
        Assert.Equal(Path.GetFullPath(copy), IdFile(copy)["path"]!.GetValue<string>());
        // The original folder and its entry are untouched.
        Assert.Equal(originalIdFile, File.ReadAllBytes(WorkspaceIdentity.FileFor(original)));
        Assert.Equal("s3cret", CreateStore(original).Get("owner")["token"]);
    }

    [Fact]
    public void A_damaged_id_file_leaves_everything_alone_and_stops_protecting_secrets()
    {
        var folder = Folder("data");
        File.WriteAllText(WorkspaceIdentity.FileFor(folder), "{ \"id\": \"cc");

        var store = CreateStore(folder);

        Assert.False(store.IsProtected);
        Assert.Empty(_keychain.Log);
        Assert.Equal("{ \"id\": \"cc", File.ReadAllText(WorkspaceIdentity.FileFor(folder)));
    }

    [Fact]
    public void An_id_file_without_an_id_is_a_folder_without_an_id()
    {
        var folder = Folder("data");
        File.WriteAllText(WorkspaceIdentity.FileFor(folder), """{ "id": "00000000-0000-0000-0000-000000000000" }""");

        var store = CreateStore(folder);

        Assert.True(store.IsProtected);
        Assert.NotEqual("00000000000000000000000000000000", IdOf(folder));
    }

    [Fact]
    public void A_keychain_that_cannot_be_opened_writes_nothing()
    {
        var folder = Folder("data");
        _keychain.FailOn = "open";

        var store = CreateStore(folder);

        Assert.False(store.IsProtected);
        Assert.False(File.Exists(WorkspaceIdentity.FileFor(folder)));
        Assert.Empty(_keychain.Entries);
    }

    [Fact]
    public void A_failed_carry_over_leaves_no_id_and_keeps_the_old_entry()
    {
        var folder = Folder("data");
        var oldEntry = Encoding.UTF8.GetBytes("""{"owner":{"token":"s3cret"}}""");
        _keychain.Entries[PathKey(folder)] = oldEntry;
        _keychain.FailOn = "write";

        var store = CreateStore(folder);

        Assert.False(store.IsProtected);
        Assert.False(File.Exists(WorkspaceIdentity.FileFor(folder)));
        Assert.Equal(oldEntry, _keychain.Entries[PathKey(folder)]);
    }

    [Fact]
    public void An_id_that_cannot_be_written_keeps_the_old_entry_so_the_next_start_can_retry()
    {
        var folder = Folder("data");
        var oldEntry = Encoding.UTF8.GetBytes("""{"owner":{"token":"s3cret"}}""");
        _keychain.Entries[PathKey(folder)] = oldEntry;
        // A folder where the file belongs makes writing it fail.
        Directory.CreateDirectory(WorkspaceIdentity.FileFor(folder));

        var store = CreateStore(folder);

        Assert.False(store.IsProtected);
        Assert.Equal(oldEntry, _keychain.Entries[PathKey(folder)]);
        Assert.DoesNotContain(_keychain.Log, operation => operation.StartsWith("clear", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class Keychain
    {
        public Dictionary<string, byte[]> Entries { get; } = [];

        /// <summary>What was done to which entry, in order. Writes and clears say whether workspace.json had an id yet.</summary>
        public List<string> Log { get; } = [];

        public string? FailOn { get; set; }

        public string DataFolder { get; set; } = "";

        public IKeychainStorage Open(string key)
        {
            Log.Add($"open {key}");
            if (FailOn == "open")
            {
                throw new InvalidOperationException("no keychain");
            }

            return new Entry(this, key);
        }

        public void Record(string operation, string key, bool withIdFileState = false) =>
            Log.Add(withIdFileState ? $"{operation} {key} idfile={IdFileState()}" : $"{operation} {key}");

        private string IdFileState()
        {
            var file = WorkspaceIdentity.FileFor(DataFolder);
            return File.Exists(file)
                ? Guid.Parse(JsonNode.Parse(File.ReadAllText(file))!["id"]!.GetValue<string>()).ToString("N")
                : "none";
        }
    }

    private sealed class Entry(Keychain keychain, string key) : IKeychainStorage
    {
        public byte[] ReadData()
        {
            keychain.Record("read", key);
            return keychain.Entries.TryGetValue(key, out var data) ? data : [];
        }

        public void WriteData(byte[] data)
        {
            keychain.Record("write", key, withIdFileState: true);
            if (keychain.FailOn == "write")
            {
                throw new IOException("keychain locked");
            }

            keychain.Entries[key] = data;
        }

        public void Clear()
        {
            keychain.Record("clear", key, withIdFileState: true);
            keychain.Entries[key] = [];
        }

        public void VerifyPersistence() => keychain.Record("verify", key);
    }
}
