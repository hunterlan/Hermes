using System.Reflection;

namespace Hermes.App.ViewModels;

/// <summary>
/// Marks a property of an editor as a field the user edits and saves. A change to it counts as an edit, so the tab
/// becomes unsaved. Properties without it (token progress, failures, derived text) are display state. Marking the
/// property is the only step: <see cref="NamesOn"/> reads it, so a new field can't be left out of a separate list.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class EditedFieldAttribute : Attribute
{
    /// <summary>The names of the properties of <paramref name="type"/> marked as edited fields.</summary>
    public static IReadOnlySet<string> NamesOn(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.IsDefined(typeof(EditedFieldAttribute), inherit: false))
            .Select(property => property.Name)
            .ToHashSet();
}
