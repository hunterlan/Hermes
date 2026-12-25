namespace Hermes.Core.Storage;

/// <summary>
/// Keeps a data folder to one running app: two instances would overwrite each other's files and race to set up
/// the folder's keychain entry. The lock is an open, unshared lock file, released when disposed or when the
/// process ends however it ends.
/// </summary>
public sealed class DataFolderLock : IDisposable
{
    private readonly FileStream _file;

    private DataFolderLock(FileStream file) => _file = file;

    public static string FileFor(string dataDirectory) => Path.Combine(dataDirectory, ".lock");

    /// <summary>Takes the folder's lock; null when another instance holds it.</summary>
    /// <exception cref="UnauthorizedAccessException">The folder or its lock file can't be created.</exception>
    /// <exception cref="IOException">
    /// The lock file can't be opened for a reason other than another instance holding it, such as a read-only or full
    /// file system or a symbolic link loop.
    /// </exception>
    public static DataFolderLock? TryAcquire(string dataDirectory)
    {
        PrivateFiles.CreateDirectory(dataDirectory);
        try
        {
            return new DataFolderLock(PrivateFiles.Open(FileFor(dataDirectory), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        // Only a lock held elsewhere means another window: a sharing or lock violation on Windows, EWOULDBLOCK on Linux
        // and macOS. Anything else (read-only or full file system, a link loop) means the folder can't be used.
        catch (IOException ex) when (StorageErrorDescriber.Classify(ex) == StorageErrorKind.FileInUse)
        {
            return null;
        }
    }

    public void Dispose() => _file.Dispose();
}
