using Hermes.Core.Models;
using Hermes.Core.Serialization;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

/// <summary>Tells how many saved requests use a variable.</summary>
internal static class VariableUsage
{
    /// <summary>For each variable name in <paramref name="collections"/>, the number of requests that mention it.</summary>
    public static Dictionary<string, int> Count(IEnumerable<CollectionModel> collections)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var request in collections.SelectMany(c => Requests(c.Items)))
        {
            var json = ModelCloner.Serialize(request);
            foreach (var name in VariableResolver.FindVariables(json).Select(m => m.Name).Distinct())
            {
                counts[name] = counts.GetValueOrDefault(name) + 1;
            }
        }

        return counts;
    }

    private static IEnumerable<HttpRequestModel> Requests(IEnumerable<CollectionNode> nodes) =>
        nodes.SelectMany(n => n switch
        {
            HttpRequestModel r => [r],
            FolderModel f => Requests(f.Items),
            _ => [],
        });
}
