namespace Hermes.App.ViewModels;

/// <summary>A row of the matrix at the moment a save started, since the user can go on editing while it is written.</summary>
internal sealed class MatrixRowEdits(MatrixRow row)
{
    private readonly string _shownName = row.Name;

    public MatrixRow Row { get; } = row;

    /// <summary>The name to save; empty for a row the user hasn't named, which isn't saved.</summary>
    public string Name { get; } = row.Name.Trim();

    public bool IsRenamed { get; } = row.SavedName is not null && row.Name.Trim() != row.SavedName;

    public IReadOnlyList<MatrixCellEdit> Cells { get; } = row.Cells.Select(cell => new MatrixCellEdit(cell, cell.Value, cell.IsSet, cell.IsEdited)).ToList();

    /// <summary>True when the row still shows what it did when the save started.</summary>
    public bool IsUnchanged => Row.Name == _shownName && Cells.All(edit => edit.IsUnchanged);

    /// <summary>Remembers these edits as saved, so only what the user changed since then counts as an edit.</summary>
    public void MarkSaved()
    {
        if (Row.Name == _shownName)
        {
            // It may have been trimmed.
            Row.Name = Name;
        }

        Row.SavedName = Name;
        foreach (var edit in Cells)
        {
            edit.Cell.MarkSaved(edit.Value, edit.IsSet);
        }
    }
}
