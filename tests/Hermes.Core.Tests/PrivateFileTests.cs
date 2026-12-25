using System.Runtime.Versioning;
using Hermes.Core.Models;
using Hermes.Core.Serialization;
using Hermes.Core.Storage;

namespace Hermes.Core.Tests;

[UnsupportedOSPlatform("windows")]
public class PrivateFileTests : IDisposable
{
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateFolder = PrivateFile | UnixFileMode.UserExecute;
    private const UnixFileMode ReadableByOthers = UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode EnterableByOthers = UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
    private const string NoUnixModes = "Windows has no Unix file modes.";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());

    [Fact]
    public void Everything_saved_in_a_new_data_folder_is_for_its_owner_only()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NoUnixModes);
        var data = Path.Combine(_dir, "parent", "data");
        using var dataLock = DataFolderLock.TryAcquire(data);
        var repo = new WorkspaceRepository(data);

        repo.SaveCollection(new CollectionModel { Name = "Api" });
        repo.SaveEnvironment(new EnvironmentModel { Name = "Local" });
        repo.SaveGlobals(new EnvironmentModel { Name = "Globals" });
        repo.SaveSession(new SessionState());
        repo.AppendHistory(new HistoryEntry { Timestamp = DateTimeOffset.Now });
        repo.SaveResponse(Guid.NewGuid(), new SavedResponse { Response = new ResponseModel { StatusCode = 200 } });
        WorkspaceIdentity.Write(data, Guid.NewGuid());

        var files = Directory.GetFiles(_dir, "*", SearchOption.AllDirectories);
        var folders = Directory.GetDirectories(_dir, "*", SearchOption.AllDirectories);
        Assert.Equal(8, files.Length);
        Assert.All(files, file => Assert.Equal(PrivateFile, File.GetUnixFileMode(file)));
        Assert.All(folders.Append(_dir), folder => Assert.Equal(PrivateFolder, File.GetUnixFileMode(folder)));
    }

    [Fact]
    public void The_temp_file_of_a_save_is_private_while_it_is_written()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NoUnixModes);
        var modes = new List<UnixFileMode>();

        JsonFileStore.WriteLines(Path.Combine(_dir, "history.jsonl"), RecordingTempModes(modes),
            HermesJsonContext.Default.HistoryEntry);

        Assert.Equal([PrivateFile], modes);
    }

    [Fact]
    public void A_rewritten_file_becomes_private_and_an_existing_folder_keeps_its_mode()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NoUnixModes);
        var path = CreateReadableByOthers("session.json");

        JsonFileStore.Write(path, new SessionState(), HermesJsonContext.Default.SessionState);

        Assert.Equal(PrivateFile, File.GetUnixFileMode(path));
        Assert.Equal(PrivateFolder | ReadableByOthers | EnterableByOthers, File.GetUnixFileMode(_dir));
    }

    [Fact]
    public void Appending_to_an_existing_file_keeps_its_mode()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NoUnixModes);
        var path = CreateReadableByOthers("history.jsonl");

        JsonFileStore.AppendLine(path, new HistoryEntry(), HermesJsonContext.Default.HistoryEntry);

        Assert.Equal(PrivateFile | ReadableByOthers, File.GetUnixFileMode(path));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    // Looks at the folder from inside the write, when only the temp file is there.
    private IEnumerable<HistoryEntry> RecordingTempModes(List<UnixFileMode> modes)
    {
        modes.AddRange(Directory.GetFiles(_dir, "*.tmp").Select(File.GetUnixFileMode));
        yield return new HistoryEntry();
    }

    // As an earlier version left them; set outright so the umask doesn't matter.
    private string CreateReadableByOthers(string name)
    {
        Directory.CreateDirectory(_dir);
        File.SetUnixFileMode(_dir, PrivateFolder | ReadableByOthers | EnterableByOthers);
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, "");
        File.SetUnixFileMode(path, PrivateFile | ReadableByOthers);
        return path;
    }
}
