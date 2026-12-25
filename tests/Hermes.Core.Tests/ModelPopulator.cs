using System.Collections;
using System.Reflection;
using Hermes.Core.Models;

namespace Hermes.Core.Tests;

/// <summary>
/// Builds an instance of a saved model with every property filled in (lists with one entry, groups created), found
/// by reflection, so a test that walks the result also reaches a property added tomorrow.
/// </summary>
internal static class ModelPopulator
{
    private const int MostRepeatsOfOneType = 2;

    public static object Create(Type type) => Create(type, []);

    private static object Create(Type type, List<Type> building)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string))
        {
            return "text";
        }

        if (type.IsEnum)
        {
            var values = Enum.GetValues(type);
            return values.GetValue(values.Length > 1 ? 1 : 0)!;
        }

        if (type.IsValueType)
        {
            return type == typeof(bool) ? true : Activator.CreateInstance(type)!;
        }

        if (type == typeof(byte[]))
        {
            return new byte[] { 1, 2 };
        }

        if (type == typeof(Uri))
        {
            return new Uri("https://example.test/");
        }

        if (ListElementTypeOf(type) is { } elementType)
        {
            return CreateList(elementType, building);
        }

        return CreateObject(type, building);
    }

    /// <summary>The element type of <c>List&lt;T&gt;</c> and <c>IReadOnlyList&lt;T&gt;</c>, otherwise null.</summary>
    public static Type? ListElementTypeOf(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() is var definition
        && (definition == typeof(List<>) || definition == typeof(IReadOnlyList<>))
            ? type.GetGenericArguments()[0]
            : null;

    private static IList CreateList(Type elementType, List<Type> building)
    {
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType))!;
        // A collection node is one of two kinds, and a folder holds more nodes, so the folders are what runs out.
        var kinds = elementType == typeof(CollectionNode) ? [typeof(FolderModel), typeof(HttpRequestModel)] : new[] { elementType };
        foreach (var kind in kinds)
        {
            if (building.Count(t => t == kind) < MostRepeatsOfOneType)
            {
                list.Add(Create(kind, building));
            }
        }

        return list;
    }

    private static object CreateObject(Type type, List<Type> building)
    {
        building.Add(type);
        var constructor = type.GetConstructor(Type.EmptyTypes) ?? type.GetConstructors().First();
        var instance = constructor.Invoke(constructor.GetParameters().Select(p => Create(p.ParameterType, building)).ToArray());
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.SetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0
                && (building.Count(t => t == property.PropertyType) < MostRepeatsOfOneType))
            {
                property.SetValue(instance, Create(property.PropertyType, building));
            }
        }

        building.RemoveAt(building.Count - 1);
        return instance;
    }
}
