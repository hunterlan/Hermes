using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>
/// The variables of an environment with a variables table's edits written into them, before they are saved.
/// </summary>
/// <param name="Variables">What the environment holds once the merge is saved.</param>
/// <param name="Shown">Each row that reached a variable, with what the row showed when it was merged. That can differ
/// from the variable when the row left a field alone that was changed elsewhere.</param>
internal sealed record VariableMerge(List<Variable> Variables, Dictionary<VariableRowViewModel, VariableBackup> Shown);
