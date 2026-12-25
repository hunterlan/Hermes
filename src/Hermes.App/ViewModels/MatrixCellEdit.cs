namespace Hermes.App.ViewModels;

/// <summary>A cell of the matrix at the moment a save started.</summary>
/// <param name="IsEdited">True when it differed from what is saved, so the save writes it.</param>
internal sealed record MatrixCellEdit(MatrixCell Cell, string Value, bool IsSet, bool IsEdited)
{
    /// <summary>True when the cell still shows what it did when the save started.</summary>
    public bool IsUnchanged => Cell.Value == Value && Cell.IsSet == IsSet;
}
