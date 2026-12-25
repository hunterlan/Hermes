namespace Hermes.Core.Storage;

/// <summary>Turns a failure of the data folder's id file (<c>workspace.json</c>) into a <see cref="StorageError"/>.</summary>
public static class IdFileErrorDescriber
{
    /// <summary>
    /// Describes why the data folder's id file (<c>workspace.json</c>) couldn't be read or written. Hermes can't find
    /// the folder's keychain entry without it. The file is never offered for moving aside, because a new id would cut
    /// the folder off from its secrets.
    /// </summary>
    public static StorageError Describe(Exception exception, string dataDirectory, StorageOperation operation)
    {
        var path = WorkspaceIdentity.FileFor(dataDirectory);
        // The identity reader wraps a JSON error in an IOException; the original says more.
        var cause = exception.InnerException is System.Text.Json.JsonException json ? json : exception;
        var error = StorageErrorDescriber.Describe(cause, path, "The data folder's id file", operation,
            file: exception is UnreadableIdFileException unreadable ? unreadable.FileState : null);
        return error.Kind == StorageErrorKind.InvalidJson
            ? error with
            {
                NextStep = "Reveal the file to repair it, then restart Hermes. If you delete it, the folder gets a new id and its old secrets are no longer found.",
                CanMoveAside = false,
            }
            : error;
    }
}
