using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Hermes.Core.Variables;

namespace Hermes.App.Controls;

/// <summary>
/// Shows a <see cref="VariableSuggestionList"/> under a text box, lined up with the <c>{{</c> being completed.
/// The gap to the box is set by its style in Themes/Styles/VariableSuggestionList.axaml.
/// </summary>
public sealed class VariableSuggestionPopup : Popup
{
    public VariableSuggestionPopup()
    {
        List = new VariableSuggestionList();
        Child = List;
        Placement = PlacementMode.BottomEdgeAlignedLeft;
        IsLightDismissEnabled = false;
    }

    public VariableSuggestionList List { get; }

    private double ListMinWidth => (double)this.FindResource("WidthSuggestionListMin")!;

    /// <summary>
    /// Opens the list with <paramref name="suggestions"/>, <paramref name="offsetX"/> from the left edge of the box it
    /// belongs to. The list slides left rather than run out past the box's right edge.
    /// </summary>
    public void Open(IReadOnlyList<VariableSuggestion> suggestions, double offsetX)
    {
        List.Show(suggestions);
        HorizontalOffset = Math.Clamp(offsetX, 0, Math.Max(0, PlacementTarget!.Bounds.Width - ListMinWidth));
        IsOpen = true;
    }
}
