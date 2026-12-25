using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hermes.Core.Variables;

namespace Hermes.App.Controls;

/// <summary>
/// The list of variables offered after <c>{{</c>. It never takes focus: the text box keeps it and moves the selection
/// with <see cref="MoveSelection"/>. Its look is in Themes/Styles/VariableSuggestionList.axaml.
/// </summary>
public sealed class VariableSuggestionList : Border
{
    private readonly ListBox _list = new() { Focusable = false };

    public VariableSuggestionList()
    {
        Child = _list;
        // Tunnel so the pick happens before the list could take focus away from the editor.
        _list.AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
    }

    /// <summary>Raised when a row is clicked.</summary>
    public event EventHandler<VariableSuggestionPickedEventArgs>? Picked;

    public IReadOnlyList<string> Names =>
        _list.ItemsSource is IEnumerable<VariableSuggestion> items ? items.Select(item => item.Name).ToList() : [];

    public VariableSuggestion? SelectedSuggestion => _list.SelectedItem is VariableSuggestion pick ? pick : null;

    /// <summary>Shows <paramref name="suggestions"/> with the first one selected.</summary>
    public void Show(IReadOnlyList<VariableSuggestion> suggestions)
    {
        _list.ItemsSource = suggestions;
        _list.SelectedIndex = 0;
    }

    /// <summary>Moves the selection by <paramref name="step"/> rows, wrapping around at either end.</summary>
    public void MoveSelection(int step)
    {
        var count = _list.ItemCount;
        _list.SelectedIndex = (_list.SelectedIndex + step + count) % count;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is VariableSuggestion pick)
        {
            e.Handled = true;
            Picked?.Invoke(this, new VariableSuggestionPickedEventArgs(pick));
        }
    }
}
