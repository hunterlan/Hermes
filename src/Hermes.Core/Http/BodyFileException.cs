namespace Hermes.Core.Http;

/// <summary>A file that the request body refers to couldn't be opened. The inner exception says why.</summary>
/// <param name="path">The path that couldn't be opened.</param>
/// <param name="innerException">Why it couldn't.</param>
/// <param name="isFolder">The path is a folder, which the code that tried to open it found out; opening one fails like missing access.</param>
public sealed class BodyFileException(string path, Exception innerException, bool isFolder = false)
    : Exception($"Couldn't read the body file '{path}'.", innerException)
{
    public string Path { get; } = path;

    /// <summary>The path is a folder, not a file.</summary>
    public bool IsFolder { get; } = isFolder;
}
