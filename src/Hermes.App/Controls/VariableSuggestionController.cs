using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Hermes.Core.Variables;

namespace Hermes.App.Controls;

/// <summary>
/// Offers variables while a <c>{{name</c> is typed in an editor: finds the matching ones, shows them in the popup, moves
/// through them with the keyboard and writes the chosen name into the text.
/// </summary>
internal sealed class VariableSuggestionController
{
    private const string Opening = "{{";
    private const string Closing = "}}";

    private readonly TextEditor _editor;
    private readonly VariableSuggestionPopup _popup;

    /// <summary>Where the name being completed starts, right after its <c>{{</c>.</summary>
    private int _nameStart;

    public VariableSuggestionController(TextEditor editor, VariableSuggestionPopup popup)
    {
        _editor = editor;
        _popup = popup;
        _popup.List.Picked += (_, picked) => Accept(picked.Suggestion);
        _editor.TextArea.Caret.PositionChanged += (_, _) => Update();
        _editor.TextArea.LostFocus += (_, _) => _popup.Close();
    }

    /// <summary>The variables to offer.</summary>
    public VariableScope Scope { get; set; } = VariableScope.Empty;

    public bool IsOpen => _popup.IsOpen;

    public IReadOnlyList<string> Names => _popup.List.Names;

    /// <summary>Opens, updates or closes the list to match the text and the caret.</summary>
    public void Update()
    {
        if (_editor.IsReadOnly || !_editor.TextArea.IsFocused ||
            !VariableCompletion.TryFindPartialVariable(_editor.Text, _editor.CaretOffset, out var nameStart, out var typed))
        {
            _popup.Close();
            return;
        }

        var suggestions = VariableCompletion.Suggest(Scope, typed);
        if (suggestions.Count == 0)
        {
            _popup.Close();
            return;
        }

        _nameStart = nameStart;
        _popup.Open(suggestions, OpeningBracesX());
    }

    /// <summary>Lets the open list use a key. False when the list is closed or has no use for it.</summary>
    public bool HandleKey(KeyEventArgs e)
    {
        if (!IsOpen)
        {
            return false;
        }

        switch (e.Key)
        {
            case Key.Down:
                _popup.List.MoveSelection(1);
                break;
            case Key.Up:
                _popup.List.MoveSelection(-1);
                break;
            case Key.Enter or Key.Tab when e.KeyModifiers == KeyModifiers.None:
                if (_popup.List.SelectedSuggestion is not { } pick)
                {
                    return false;
                }

                Accept(pick);
                break;
            case Key.Escape:
                _popup.Close();
                break;
            default:
                return false;
        }
        e.Handled = true;
        return true;
    }

    /// <summary>Lines the list up under the <c>{{</c> rather than the left edge of a long URL.</summary>
    private double OpeningBracesX()
    {
        var textView = _editor.TextArea.TextView;
        var location = _editor.Document.GetLocation(Math.Max(0, _nameStart - Opening.Length));
        return textView.GetVisualPosition(new TextViewPosition(location), VisualYPosition.LineBottom).X - textView.ScrollOffset.X;
    }

    /// <summary>Replaces the partial name under the caret with <paramref name="pick"/> and closes the braces.</summary>
    private void Accept(VariableSuggestion pick)
    {
        var text = _editor.Text;
        // Also swallow the rest of a name being edited in place, e.g. the "rl" in "{{baseU|rl}}".
        var end = _editor.CaretOffset;
        while (end < text.Length && text[end] is not ('{' or '}') && !char.IsWhiteSpace(text[end]))
        {
            end++;
        }

        if (string.CompareOrdinal(text, end, Closing, 0, Closing.Length) == 0)
        {
            end += Closing.Length;
        }

        var insert = pick.Name + Closing;
        _editor.Document.Replace(_nameStart, end - _nameStart, insert);
        _editor.CaretOffset = _nameStart + insert.Length;
        _popup.Close();
        _editor.TextArea.Focus();
    }
}
