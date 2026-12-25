using System.Reflection;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Auth;
using Hermes.Core.Models.Auth;

namespace Hermes.App.Tests;

/// <summary>
/// Every field the auth editor edits is marked <see cref="EditedFieldAttribute"/>. A new one that isn't marked, or that
/// doesn't reach the saved model, fails here instead of silently leaving the tab looking unchanged.
/// </summary>
public class AuthEditedFieldTests
{
    /// <summary>Properties with a public setter that are progress or failure shown to the user, not something saved.</summary>
    private static readonly Dictionary<Type, string[]> DisplayState = new()
    {
        [typeof(AuthEditorViewModel)] = [],
        [typeof(OAuth2EditorViewModel)] = [nameof(OAuth2EditorViewModel.TokenStatus), nameof(OAuth2EditorViewModel.AuthorizationUrl),
            nameof(OAuth2EditorViewModel.IsFetchingToken), nameof(OAuth2EditorViewModel.Failure)],
    };

    private sealed record Field(object Owner, PropertyInfo Property);

    private static AuthEditorViewModel CreateEditor(OAuth2Service oauth)
    {
        var editor = new AuthEditorViewModel(oauth, _ => Task.FromResult(false), _ => Task.CompletedTask, new TestAuthEditorContext(), allowInherit: true);
        editor.Load(new AuthConfig { Type = AuthType.Basic });
        return editor;
    }

    private static IEnumerable<PropertyInfo> SettableProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.SetMethod?.IsPublic == true);

    private static IEnumerable<Field> EditedFields(AuthEditorViewModel editor) =>
        new object[] { editor, editor.OAuth }.SelectMany(owner => SettableProperties(owner.GetType())
            .Where(property => property.IsDefined(typeof(EditedFieldAttribute)))
            .Select(property => new Field(owner, property)));

    /// <summary>A value different from the current one: any text, the other bool, or another member of the option's enum.</summary>
    private static object ChangedValue(Field field)
    {
        var type = field.Property.PropertyType;
        var current = field.Property.GetValue(field.Owner);
        if (type == typeof(string))
        {
            return "changed";
        }

        if (type == typeof(bool))
        {
            return !(bool)current!;
        }

        var valueType = type.GetGenericArguments().Single();
        var currentValue = type.GetProperty("Value")!.GetValue(current);
        var other = Enum.GetValues(valueType).Cast<object>().First(value => !value.Equals(currentValue));
        return Activator.CreateInstance(type, "changed", other)!;
    }

    private static string Serialize(AuthConfig model) => JsonSerializer.Serialize(model);

    [AvaloniaFact]
    public void Every_settable_property_is_an_edited_field_or_known_display_state()
    {
        using var oauth = new OAuth2Service();
        var editor = CreateEditor(oauth);

        foreach (var owner in new object[] { editor, editor.OAuth })
        {
            var unclassified = SettableProperties(owner.GetType())
                .Where(property => !property.IsDefined(typeof(EditedFieldAttribute)) && !DisplayState[owner.GetType()].Contains(property.Name))
                .Select(property => property.Name)
                .ToList();

            Assert.True(unclassified.Count == 0,
                $"{owner.GetType().Name}: mark [EditedField] on {string.Join(", ", unclassified)}, or list it as display state in this test.");
        }
    }

    [AvaloniaFact]
    public void Editing_any_marked_field_raises_changed_once_and_changes_the_saved_model()
    {
        using var oauth = new OAuth2Service();
        var editor = CreateEditor(oauth);
        var fields = EditedFields(editor).ToList();
        Assert.True(fields.Count >= 20);
        var changes = 0;
        editor.Changed += () => changes++;

        foreach (var field in fields)
        {
            var before = Serialize(editor.ToModel());
            changes = 0;

            field.Property.SetValue(field.Owner, ChangedValue(field));

            Assert.True(changes == 1, $"{field.Property.Name} raised Changed {changes} times, not once.");
            Assert.True(before != Serialize(editor.ToModel()), $"{field.Property.Name} is not part of ToModel.");
        }
    }

    [AvaloniaFact]
    public void Every_marked_field_survives_a_save_and_load()
    {
        using var oauth = new OAuth2Service();
        var edited = CreateEditor(oauth);
        foreach (var field in EditedFields(edited))
        {
            field.Property.SetValue(field.Owner, ChangedValue(field));
        }

        var saved = edited.ToModel();
        var reopened = CreateEditor(oauth);
        reopened.Load(saved);

        Assert.Equal(Serialize(saved), Serialize(reopened.ToModel()));
    }
}
