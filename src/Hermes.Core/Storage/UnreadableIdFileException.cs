namespace Hermes.Core.Storage;

/// <summary>
/// The data folder's id file exists but its content couldn't be parsed. It is an <see cref="IOException"/> so that it is
/// treated like any unreadable file (a new id would cut the folder off from its secrets), and it carries what the reader
/// found out about the file so that describing it needn't read it again.
/// </summary>
public sealed class UnreadableIdFileException(string message, Exception inner, JsonFileState fileState)
    : IOException(message, inner)
{
    public JsonFileState FileState { get; } = fileState;
}
