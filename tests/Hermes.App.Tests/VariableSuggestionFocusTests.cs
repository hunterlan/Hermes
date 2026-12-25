using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Hermes.App.Controls;
using Hermes.Core.Variables;

namespace Hermes.App.Tests;

/// <summary>The suggestion list and the text box after focus leaves, comes back, or the window is deactivated.</summary>
public class VariableSuggestionFocusTests
{
    private static (Window Window, VariableTextBox Box, TextBox Other) ShowWithNeighbour()
    {
        var box = new VariableTextBox { Variables = new VariableScopeBuilder().Set("baseUrl", "https://api.test").Set("basePath", "/v1").Set("token", "t").Build() };
        var other = new TextBox();
        var window = new Window { Content = new StackPanel { Children = { box, other } }, Width = 600, Height = 240 };
        window.Show();
        box.FocusEditor();
        UiTestHelpers.Pump();
        return (window, box, other);
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        UiTestHelpers.Pump();
    }

    private static TextEditor EditorOf(VariableTextBox box) => box.GetVisualDescendants().OfType<TextEditor>().Single();

    [AvaloniaFact]
    public void Losing_focus_closes_the_list_and_coming_back_lets_the_box_work_again()
    {
        var (window, box, other) = ShowWithNeighbour();
        window.KeyTextInput("{{ba");
        UiTestHelpers.Pump();
        Assert.True(box.IsSuggestionListOpen);

        other.Focus();
        UiTestHelpers.Pump();
        Assert.False(box.IsSuggestionListOpen);
        Assert.False(EditorOf(box).TextArea.IsFocused);

        box.FocusEditor();
        UiTestHelpers.Pump();
        Assert.Equal("{{ba", box.Text);
        window.KeyTextInput("seP");
        UiTestHelpers.Pump();
        Assert.Equal("{{baseP", box.Text);
        Assert.True(box.IsSuggestionListOpen);
        Assert.Equal(["basePath"], box.SuggestionNames);

        Press(window, PhysicalKey.Enter);
        Assert.Equal("{{basePath}}", box.Text);
        window.KeyTextInput("/z");
        Assert.Equal("{{basePath}}/z", box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Text_set_from_the_binding_while_unfocused_shows_and_edits_normally()
    {
        var (window, box, other) = ShowWithNeighbour();
        other.Focus();
        UiTestHelpers.Pump();

        box.Text = "https://x/{{token}}";
        UiTestHelpers.Pump();
        Assert.Equal("https://x/{{token}}", EditorOf(box).Text);
        Assert.False(box.IsSuggestionListOpen);

        box.FocusEditor();
        UiTestHelpers.Pump();
        EditorOf(box).CaretOffset = EditorOf(box).Document.TextLength;
        window.KeyTextInput("?q=1");
        Assert.Equal("https://x/{{token}}?q=1", box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Deactivating_the_window_with_the_list_open_leaves_the_box_usable()
    {
        var (window, box, _) = ShowWithNeighbour();
        window.KeyTextInput("{{ba");
        UiTestHelpers.Pump();
        Assert.True(box.IsSuggestionListOpen);

        // The window loses focus: the text area stops being focused, as when another application is raised.
        var other = new Window { Content = new TextBox(), Width = 200, Height = 100 };
        other.Show();
        other.Activate();
        UiTestHelpers.Pump();
        window.Activate();
        UiTestHelpers.Pump();

        box.FocusEditor();
        UiTestHelpers.Pump();
        window.KeyTextInput("s");
        UiTestHelpers.Pump();
        Assert.Equal("{{bas", box.Text);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("{{basePath}}", box.Text);
        other.Close();
        window.Close();
    }
}
