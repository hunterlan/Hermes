using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Hermes.App.Controls;
using Hermes.Core.Variables;

namespace Hermes.App.Tests;

/// <summary>
/// Pins how the suggestion list of <see cref="VariableTextBox"/> behaves: moving, accepting, closing, where it
/// opens, and that the text box keeps working after it loses and regains focus.
/// </summary>
public class VariableSuggestionBehaviourTests
{
    private const double ListMinWidth = 260;

    private static VariableScope Scope() =>
        new VariableScopeBuilder().Set("baseUrl", "https://api.test").Set("basePath", "/v1").Set("token", "t").Build();

    private static (Window Window, VariableTextBox Box) Show(string text = "", double width = 600)
    {
        var box = new VariableTextBox { Text = text, Variables = Scope() };
        var window = new Window { Content = box, Width = width, Height = 240 };
        window.Show();
        box.FocusEditor();
        UiTestHelpers.Pump();
        return (window, box);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        UiTestHelpers.Pump();
    }

    private static Popup PopupOf(VariableTextBox box) => box.GetLogicalDescendants().OfType<Popup>().Single();

    private static ListBox ListOf(VariableTextBox box) =>
        Assert.IsAssignableFrom<Visual>(PopupOf(box).Child).GetVisualDescendants().OfType<ListBox>().Single();

    private static TextEditor EditorOf(VariableTextBox box) => box.GetVisualDescendants().OfType<TextEditor>().Single();

    [AvaloniaFact]
    public void Arrow_keys_wrap_around_the_list()
    {
        var (window, box) = Show();
        window.KeyTextInput("{{");
        UiTestHelpers.Pump();
        var list = ListOf(box);
        Assert.Equal(0, list.SelectedIndex);

        Press(window, PhysicalKey.ArrowUp);
        Assert.Equal(list.ItemCount - 1, list.SelectedIndex);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal(0, list.SelectedIndex);
        Assert.True(box.IsSuggestionListOpen);
        window.Close();
    }

    [AvaloniaFact]
    public void Tab_accepts_the_selected_suggestion_and_keeps_focus_in_the_box()
    {
        var (window, box) = Show();
        window.KeyTextInput("{{ba");
        UiTestHelpers.Pump();
        Press(window, PhysicalKey.Tab);

        Assert.Equal("{{basePath}}", box.Text);
        Assert.False(box.IsSuggestionListOpen);
        Assert.True(EditorOf(box).TextArea.IsFocused);
        Assert.Equal(box.Text!.Length, EditorOf(box).CaretOffset);
        window.Close();
    }

    [AvaloniaFact]
    public void Enter_with_the_list_open_accepts_instead_of_submitting()
    {
        var (window, box) = Show();
        var submitted = 0;
        box.SubmitCommand = new TestCommand(() => submitted++);
        window.KeyTextInput("{{to");
        UiTestHelpers.Pump();
        Press(window, PhysicalKey.Enter);
        Assert.Equal("{{token}}", box.Text);
        Assert.Equal(0, submitted);

        Press(window, PhysicalKey.Enter);
        Assert.Equal(1, submitted);
        window.Close();
    }

    [AvaloniaFact]
    public void Accepting_in_the_middle_of_a_name_replaces_the_rest_and_its_braces()
    {
        var (window, box) = Show("{{baseU}}/x");
        var editor = EditorOf(box);
        editor.CaretOffset = 6; // after "{{base"
        UiTestHelpers.Pump();
        Assert.True(box.IsSuggestionListOpen);

        Press(window, PhysicalKey.Enter);
        Assert.Equal("{{basePath}}/x", box.Text);
        Assert.Equal("{{basePath}}".Length, editor.CaretOffset);
        window.Close();
    }

    [AvaloniaFact]
    public void Undo_after_accepting_restores_the_typed_text_in_one_step()
    {
        var (window, box) = Show();
        window.KeyTextInput("{{ba");
        UiTestHelpers.Pump();
        Press(window, PhysicalKey.Enter);
        Assert.Equal("{{basePath}}", box.Text);

        Assert.True(EditorOf(box).Undo());
        UiTestHelpers.Pump();
        Assert.Equal("{{ba", box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Clicking_a_row_accepts_it_and_leaves_the_caret_after_the_braces()
    {
        var (window, box) = Show();
        window.KeyTextInput("{{ba");
        UiTestHelpers.Pump();
        var row = ListOf(box).GetVisualDescendants().OfType<ListBoxItem>().ElementAt(1);
        var point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;

        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        UiTestHelpers.Pump();

        Assert.Equal("{{baseUrl}}", box.Text);
        Assert.False(box.IsSuggestionListOpen);
        Assert.True(EditorOf(box).TextArea.IsFocused);
        Assert.Equal(box.Text!.Length, EditorOf(box).CaretOffset);
        window.Close();
    }

    [AvaloniaFact]
    public void Typing_further_narrows_the_list_and_deleting_the_braces_closes_it()
    {
        var (window, box) = Show();
        window.KeyTextInput("{{b");
        UiTestHelpers.Pump();
        Assert.True(box.SuggestionNames.Count >= 2);
        window.KeyTextInput("aseU");
        UiTestHelpers.Pump();
        Assert.Equal(["baseUrl"], box.SuggestionNames);
        Assert.Equal(0, ListOf(box).SelectedIndex);

        EditorOf(box).Document.Text = "plain";
        UiTestHelpers.Pump();
        Assert.False(box.IsSuggestionListOpen);
        window.Close();
    }

    [AvaloniaFact]
    public void The_list_opens_under_the_braces_and_stays_inside_the_box_near_the_right_edge()
    {
        var (window, box) = Show("{{", width: 600);
        EditorOf(box).CaretOffset = 2;
        UiTestHelpers.Pump();
        var popup = PopupOf(box);
        Assert.True(box.IsSuggestionListOpen);
        Assert.InRange(popup.HorizontalOffset, 0, 20);

        var longPrefix = new string('m', 120);
        EditorOf(box).Document.Text = longPrefix + "{{";
        EditorOf(box).CaretOffset = EditorOf(box).Document.TextLength;
        UiTestHelpers.Pump();
        Assert.True(box.IsSuggestionListOpen);
        Assert.Equal(box.Bounds.Width - ListMinWidth, popup.HorizontalOffset, 1);
        Assert.Equal(PlacementMode.BottomEdgeAlignedLeft, popup.Placement);
        window.Close();
    }

    [AvaloniaFact]
    public void A_box_narrower_than_the_list_opens_it_at_the_left_edge()
    {
        var (window, box) = Show("{{", width: 200);
        EditorOf(box).CaretOffset = 2;
        UiTestHelpers.Pump();
        Assert.Equal(0, PopupOf(box).HorizontalOffset);
        window.Close();
    }

    [AvaloniaFact]
    public void The_list_is_as_wide_as_its_widest_row_between_its_minimum_and_maximum()
    {
        var box = new VariableTextBox
        {
            Text = "",
            Variables = new VariableScopeBuilder().Set("aVeryLongVariableNameThatKeepsGoing", new string('v', 200)).Build(),
        };
        var window = new Window { Content = box, Width = 900, Height = 240 };
        window.Show();
        box.FocusEditor();
        UiTestHelpers.Pump();
        window.KeyTextInput("{{");
        UiTestHelpers.Pump();

        var list = ListOf(box);
        Assert.InRange(list.Bounds.Width, ListMinWidth, 460);
        Assert.True(list.Bounds.Width > 400);
        window.Close();
    }

    [AvaloniaFact]
    public void Read_only_boxes_never_open_the_list()
    {
        var (window, box) = Show();
        box.IsReadOnly = true;
        window.KeyTextInput("{{");
        UiTestHelpers.Pump();
        Assert.False(box.IsSuggestionListOpen);
        window.Close();
    }

    private sealed class TestCommand(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute();
    }
}
