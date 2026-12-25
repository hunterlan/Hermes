using System.Text.Json.Nodes;

namespace Hermes.Core.Tests;

internal static class JsonArrayNullExtensions
{
    /// <summary>The array with a null before its first entry and one after its last.</summary>
    public static JsonArray WithNullsAround(this JsonNode array)
    {
        var result = new JsonArray { null };
        foreach (var entry in array.AsArray().ToList())
        {
            result.Add(JsonNode.Parse(entry?.ToJsonString() ?? "null"));
        }

        result.Add(null);
        return result;
    }
}
