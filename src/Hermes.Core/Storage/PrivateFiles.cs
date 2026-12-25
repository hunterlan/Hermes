namespace Hermes.Core.Storage;

/// <summary>
/// Creates the files and folders Hermes keeps for itself so that only their owner can use them: they can hold
/// secrets as plain text, and response data. On Linux and macOS new files are 0600 and new folders 0700; what
/// already exists keeps its mode. Windows has no such modes, so the folder's own permissions apply there.
/// </summary>
internal static class PrivateFiles
{
    private const UnixFileMode FilePermissions = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode FolderPermissions = FilePermissions | UnixFileMode.UserExecute;

    /// <summary>Creates the folder and any missing parents.</summary>
    public static void CreateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }
        // .NET gives the mode to the last folder only, so missing parents are created one at a time.
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } parent && !Directory.Exists(parent))
        {
            CreateDirectory(parent);
        }

        Directory.CreateDirectory(path, FolderPermissions);
    }

    /// <summary>Opens a file, creating it if needed.</summary>
    /// <param name="mode">A mode that can create the file; .NET rejects a create mode with the others.</param>
    public static FileStream Open(string path, FileMode mode, FileAccess access, FileShare share = FileShare.Read)
    {
        var options = new FileStreamOptions { Mode = mode, Access = access, Share = share };
        // Set as the file is created, so it is never readable by others, not even for a moment.
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = FilePermissions;
        }

        return new FileStream(path, options);
    }
}
