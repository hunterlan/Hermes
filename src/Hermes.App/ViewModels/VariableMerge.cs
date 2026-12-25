using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>
/// The variables of an environment with a variables table's edits written into them, before they are saved.
/// </summary>
/// <param name="Variables">What the environment holds once the merge is saved.</param>
/// <param name="Rows">The rows of the table when it was merged, in order.</param>
internal sealed record VariableMerge(List<Variable> Variables, IReadOnlyList<MergedVariableRow> Rows);
