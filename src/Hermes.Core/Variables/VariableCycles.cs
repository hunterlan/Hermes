using System.Collections.Frozen;

namespace Hermes.Core.Variables;

/// <summary>
/// Finds the variables whose value leads back to themselves, directly or through other variables. Only references
/// written in a value count: one assembled while expanding is left to the resolver's depth and size limits.
/// </summary>
internal static class VariableCycles
{
    public static FrozenSet<string> Find(IReadOnlyDictionary<string, string> values)
    {
        var search = new Search(values);
        foreach (var name in values.Keys)
        {
            search.Visit(name);
        }

        return search.Cyclic.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Tarjan's strongly connected components, with its own stack: an imported chain of variables can be long enough
    /// to overflow the call stack.
    /// </summary>
    private sealed class Search(IReadOnlyDictionary<string, string> values)
    {
        private readonly Dictionary<string, Node> _visited = new(StringComparer.Ordinal);
        private readonly Stack<Node> _component = new();
        private readonly Stack<Node> _path = new();

        public List<string> Cyclic { get; } = [];

        public void Visit(string root)
        {
            if (_visited.ContainsKey(root))
            {
                return;
            }

            Enter(root);
            while (_path.TryPeek(out var node))
            {
                if (node.Next < node.References.Length)
                {
                    var reference = node.References[node.Next++];
                    if (!_visited.TryGetValue(reference, out var target))
                    {
                        Enter(reference);
                    }
                    else if (target.InComponent)
                    {
                        node.LowLink = Math.Min(node.LowLink, target.Index);
                    }

                    continue;
                }

                _path.Pop();
                if (_path.TryPeek(out var parent))
                {
                    parent.LowLink = Math.Min(parent.LowLink, node.LowLink);
                }

                if (node.LowLink == node.Index)
                {
                    CloseComponent(node);
                }
            }
        }

        private void Enter(string name)
        {
            var references = VariableResolver.FindVariables(values[name])
                .Select(match => match.Name)
                .Where(values.ContainsKey)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var node = new Node(name, references, _visited.Count);
            _visited.Add(name, node);
            _component.Push(node);
            _path.Push(node);
        }

        private void CloseComponent(Node root)
        {
            // A variable on its own is only a cycle when it refers to itself.
            var isCycle = _component.Peek() != root || root.References.Contains(root.Name, StringComparer.Ordinal);
            Node member;
            do
            {
                member = _component.Pop();
                member.InComponent = false;
                if (isCycle)
                {
                    Cyclic.Add(member.Name);
                }
            }
            while (member != root);
        }
    }

    private sealed class Node(string name, string[] references, int index)
    {
        public string Name { get; } = name;
        public string[] References { get; } = references;
        public int Index { get; } = index;
        public int LowLink { get; set; } = index;
        public int Next { get; set; }
        public bool InComponent { get; set; } = true;
    }
}
