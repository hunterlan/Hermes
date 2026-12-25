namespace Hermes.App.ViewModels;

/// <summary>A row of a variables table at the moment its edits were merged.</summary>
/// <param name="Row">The row, which the user can go on editing while the merge is written.</param>
/// <param name="Shown">The variable it stands for, with what the row showed then. That can differ from the variable
/// when the row left a field alone that was changed elsewhere.</param>
internal sealed record MergedVariableRow(VariableRowViewModel Row, VariableBackup Shown);
