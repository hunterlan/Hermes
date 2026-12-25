using System.Text.RegularExpressions;

namespace Hermes.Core.Variables;

public static partial class VariableResolver
{
    /// <summary>
    /// How many characters expanding variables may add to a text. The text's own length doesn't count, so a large
    /// body is never cut.
    /// </summary>
    public const int MaxExpandedLength = 1024 * 1024;

    private const int MaxDepth = 10;

    [GeneratedRegex(@"\{\{([^{}]+?)\}\}")]
    private static partial Regex VariablePattern();

    /// <summary>Finds all <c>{{name}}</c> occurrences in <paramref name="text"/>.</summary>
    public static IEnumerable<VariableMatch> FindVariables(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            yield break;
        }

        foreach (Match m in VariablePattern().Matches(text))
        {
            yield return new VariableMatch(m.Index, m.Length, m.Groups[1].Value.Trim());
        }
    }

    /// <summary>
    /// Whether <paramref name="text"/> is nothing but <c>{{name}}</c> references and whitespace, e.g. "{{token}}".
    /// Such text shows no secret itself, only where the value comes from.
    /// </summary>
    public static bool IsOnlyVariables(string? text) =>
        !string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(VariablePattern().Replace(text, ""));

    public static bool IsDynamic(string name) => name.StartsWith('$');

    /// <summary>
    /// Whether <paramref name="name"/> can be resolved, either from the scope (unless it refers back to itself) or as
    /// a dynamic variable.
    /// </summary>
    public static bool CanResolve(string name, VariableScope scope) =>
        scope.TryGet(name, out _) ? !scope.IsCyclic(name) : IsDynamic(name) && DynamicVariables.Exists(name);

    /// <summary>
    /// Replaces <c>{{name}}</c> with values from the scope. Unknown variables are left untouched, and so are those
    /// that refer back to themselves and those that would grow the text past <see cref="MaxExpandedLength"/>.
    /// A scope that masks secrets gives the same text with the parts that came from a secret masked.
    /// </summary>
    public static string Resolve(string? text, VariableScope scope)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains("{{", StringComparison.Ordinal))
        {
            return text ?? "";
        }

        var secretParts = scope.MasksSecrets ? new SecretParts() : null;
        var current = text;
        var maxLength = (long)text.Length + MaxExpandedLength;
        for (var depth = 0; depth < MaxDepth; depth++)
        {
            var changed = false;
            // Checked at every replacement: one pass alone can multiply a text many times.
            long length = current.Length;
            var next = VariablePattern().Replace(current, m =>
            {
                var name = m.Groups[1].Value.Trim();
                var found = scope.TryGet(name, out var value)
                    ? !scope.IsCyclic(name)
                    : IsDynamic(name) && scope.TryResolveDynamic(name, out value);
                if (!found || length + value.Length - m.Length > maxLength)
                {
                    return m.Value;
                }

                length += value.Length - m.Length;
                changed = true;
                secretParts?.AddReplacement(m.Index, m.Length, value.Length, scope.IsSecret(name));
                return value;
            });
            current = next;
            secretParts?.EndPass();
            if (!changed || !current.Contains("{{", StringComparison.Ordinal))
            {
                break;
            }
        }
        return secretParts?.Mask(current) ?? current;
    }

    /// <summary>
    /// Like <see cref="Resolve"/>, for a text that is a credential as a whole: a scope that masks secrets masks all of
    /// it, typed in or not. A blank one stays blank, since nothing is sent for it.
    /// </summary>
    public static string ResolveCredential(string? text, VariableScope scope)
    {
        // Resolved even when masked, so that the dynamic values it uses aren't handed to the next text.
        var resolved = Resolve(text, scope);
        return scope.MasksSecrets && !string.IsNullOrWhiteSpace(resolved) ? VariableScope.MaskedValue : resolved;
    }
}
