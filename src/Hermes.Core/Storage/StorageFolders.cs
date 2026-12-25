namespace Hermes.Core.Storage;

internal static class StorageFolders
{
    /// <summary>
    /// Removes a folder Hermes has emptied of its own files. A folder that still holds anything (a file Hermes never
    /// wrote, a subfolder) is kept, and nothing is deleted recursively.
    /// </summary>
    public static void DeleteIfEmpty(string folder)
    {
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }
}
