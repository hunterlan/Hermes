using Hermes.Core.Variables;

namespace Hermes.App.Controls;

/// <summary>The hover text for a <c>{{variable}}</c>: its value, or why it can't be resolved.</summary>
public static class VariableTipText
{
    public static string For(string name, VariableScope scope) =>
        scope.TryGetDisplay(name, out var value)
            ? scope.IsCyclic(name)
                ? $"{name}\nUnresolved variable: its value refers back to itself."
                : $"{name}\n{(value.Length == 0 ? "(empty)" : value)}"
            : VariableResolver.IsDynamic(name) && VariableResolver.CanResolve(name, scope)
                ? $"{name}\nDynamic variable, generated when the request is sent"
                : $"{name}\nUnresolved variable. Define it in an environment, globals or collection variables.";
}
