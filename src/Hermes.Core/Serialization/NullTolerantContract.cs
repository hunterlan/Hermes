using System.Collections;
using System.Text.Json.Serialization.Metadata;

namespace Hermes.Core.Serialization;

/// <summary>
/// Makes a JSON <c>null</c> behave like a missing field wherever the model doesn't allow null, so a hand-edited
/// <c>"headers": null</c> loads as no headers instead of leaving a null that crashes the code using it later.
/// What the model allows is read from its nullability annotations (<c>List&lt;T&gt;</c> versus <c>List&lt;T&gt;?</c>),
/// so a property added later is covered without being listed here. A null for a number, flag or enum is not
/// tolerated: it has no default to fall back on, so the file is still reported as damaged.
/// </summary>
internal static class NullTolerantContract
{
    /// <summary>Meant for <c>WithAddedModifier</c>: adjusts the contract of every type the serializer builds.</summary>
    public static void Apply(JsonTypeInfo typeInfo)
    {
        switch (typeInfo.Kind)
        {
            case JsonTypeInfoKind.Object:
                KeepDefaultsForNull(typeInfo);
                break;
            case JsonTypeInfoKind.Enumerable:
            case JsonTypeInfoKind.Dictionary:
                DropNullEntriesAfterReading(typeInfo);
                break;
        }
    }

    // A null for a property the model says is never null is skipped, so the value the model starts with stays
    // (an empty list, default settings). A nullable property keeps taking null.
    private static void KeepDefaultsForNull(JsonTypeInfo typeInfo)
    {
        foreach (var property in typeInfo.Properties)
        {
            // Constructor parameters and init-only properties are filled in while the object is created, so a null can't be
            // skipped here. The model replaces it itself, as ResponseModel does.
            var isFilledOnCreation = property.AssociatedParameter is not null;
            if (property.PropertyType.IsValueType || property.IsSetNullable || isFilledOnCreation || property.Set is not { } set)
            {
                continue;
            }

            property.Set = (owner, value) =>
            {
                if (value is not null)
                {
                    set(owner, value);
                }
            };
        }
    }

    // A null inside a list or among a dictionary's values is dropped; the others keep their order.
    private static void DropNullEntriesAfterReading(JsonTypeInfo typeInfo)
    {
        if (!typeInfo.Type.IsValueType)
        {
            typeInfo.OnDeserialized += DropNullEntries;
        }
    }

    private static void DropNullEntries(object collection)
    {
        switch (collection)
        {
            case IList list:
                DropNulls(list);
                break;
            case IDictionary dictionary:
                DropNullValues(dictionary);
                break;
        }
    }

    private static void DropNulls(IList list)
    {
        var kept = 0;
        for (var index = 0; index < list.Count; index++)
        {
            if (list[index] is { } entry)
            {
                if (kept != index)
                {
                    list[kept] = entry;
                }

                kept++;
            }
        }

        for (var index = list.Count - 1; index >= kept; index--)
        {
            list.RemoveAt(index);
        }
    }

    private static void DropNullValues(IDictionary dictionary)
    {
        List<object>? nullKeys = null;
        foreach (DictionaryEntry entry in dictionary)
        {
            if (entry.Value is null)
            {
                (nullKeys ??= []).Add(entry.Key);
            }
        }

        foreach (var key in nullKeys ?? [])
        {
            dictionary.Remove(key);
        }
    }
}
