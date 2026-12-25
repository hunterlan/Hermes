using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hermes.Core.Models;

namespace Hermes.Core.Tests;

/// <summary>Finds the fields of a saved model that must never be null, breaks them in its JSON, and finds what stayed null after loading.</summary>
internal static class NullFieldWalker
{
    private static readonly NullabilityInfoContext Nullability = new();

    public const string NullVariant = "null";
    public const string NullInListVariant = "[null]";

    public sealed record Field(string Path, string[] Steps, IReadOnlyList<string> Variants);

    private static bool MayBeNull(PropertyInfo property) =>
        Nullability.Create(property).ReadState == NullabilityState.Nullable;

    public static IEnumerable<Field> NeverNullFields(Type type, JsonNode node, List<string> path)
    {
        if (node is not JsonObject obj)
        {
            yield break;
        }

        type = obj["$kind"]?.GetValue<string>() switch
        {
            "folder" => typeof(FolderModel),
            "request" => typeof(HttpRequestModel),
            _ => type,
        };
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (property.PropertyType.IsValueType || obj[name] is not { } value
                || property.SetMethod is not { IsPublic: true })
            {
                continue;
            }

            var here = new List<string>(path) { name };
            // A field that may be null keeps it, but what is inside it is checked like the rest.
            if (!MayBeNull(property))
            {
                yield return new Field(string.Join("/", here), here.ToArray(), value is JsonArray ? [NullVariant, NullInListVariant] : [NullVariant]);
            }

            var inner = ModelPopulator.ListElementTypeOf(property.PropertyType);
            var child = value is JsonArray { Count: > 0 } list ? list[0] : value;
            var childPath = new List<string>(here);
            if (value is JsonArray)
            {
                childPath[^1] = name + "[0]";
            }

            foreach (var field in NeverNullFields(inner ?? property.PropertyType, child!, childPath))
            {
                yield return field;
            }
        }
    }

    // Sets the field the steps lead to to null, or puts nulls into the list it holds.
    public static JsonNode Break(JsonNode root, string[] steps, string variant)
    {
        var current = root;
        for (var index = 0; index < steps.Length; index++)
        {
            var step = steps[index];
            var element = step.EndsWith("[0]", StringComparison.Ordinal);
            var name = element ? step[..^3] : step;
            var owner = current.AsObject();
            if (index == steps.Length - 1)
            {
                owner[name] = variant == NullVariant ? null : owner[name]!.WithNullsAround();
                return root;
            }

            current = element ? owner[name]!.AsArray()[0]! : owner[name]!;
        }

        return root;
    }

    public static IEnumerable<string> NullsLeftIn(object? value, string path)
    {
        if (value is null || value.GetType().Namespace?.StartsWith("Hermes", StringComparison.Ordinal) != true && value is not IList)
        {
            yield break;
        }

        if (value is IList list)
        {
            for (var index = 0; index < list.Count; index++)
            {
                if (list[index] is null)
                {
                    yield return $"{path}[{index}] is null";
                }
                else
                {
                    foreach (var problem in NullsLeftIn(list[index], $"{path}[{index}]"))
                    {
                        yield return problem;
                    }
                }
            }

            yield break;
        }

        foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.PropertyType.IsValueType)
            {
                continue;
            }

            var inner = property.GetValue(value);
            if (inner is null)
            {
                if (!MayBeNull(property))
                {
                    yield return $"{path}.{property.Name} is null";
                }

                continue;
            }

            foreach (var problem in NullsLeftIn(inner, $"{path}.{property.Name}"))
            {
                yield return problem;
            }
        }
    }
}
