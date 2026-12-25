using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

/// <summary>The question asked before sending a request whose variables have no value.</summary>
public static class UnresolvedVariablesMessage
{
    /// <summary>
    /// Says what would be sent for each of <paramref name="names"/>: nothing for a variable that is defined but empty,
    /// the literal {{name}} for any other.
    /// </summary>
    public static string Create(IReadOnlyList<string> names, VariableScope scope, string? environmentName)
    {
        var empty = names.Where(name => IsEmpty(name, scope)).ToList();
        var literal = names.Except(empty).ToList();
        var where = environmentName is null ? "with no environment selected" : $"in {environmentName}";
        var sentences = new List<string>();
        if (literal.Count > 0)
        {
            sentences.Add($"{Join(literal)} {(literal.Count == 1 ? "has" : "have")} no value {where}, so the literal text would be sent.");
        }

        if (empty.Count > 0)
        {
            sentences.Add($"{Join(empty)} {(empty.Count == 1 ? "is" : "are")} empty {where}, so nothing would be sent in {(empty.Count == 1 ? "its" : "their")} place.");
        }

        return string.Join("\n\n", sentences);
    }

    private static bool IsEmpty(string name, VariableScope scope) => scope.TryGet(name, out var value) && value.Length == 0;

    private static string Join(IEnumerable<string> names) => string.Join(", ", names.Select(name => "{{" + name + "}}"));
}
