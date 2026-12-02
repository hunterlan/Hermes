using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hermes.App.Views.Dialogs;

namespace Hermes.App.Tests;

/// <summary>The sizes and the palette scrim come from the theme tokens, not from literal values in code or markup.</summary>
public class DialogAndBackdropTokenTests
{
    private static double DoubleToken(string key) => (double)Application.Current!.FindResource(key)!;

    private static Thickness ThicknessToken(string key) => (Thickness)Application.Current!.FindResource(key)!;

    [AvaloniaFact]
    public void Message_dialog_width_and_padding_come_from_the_tokens()
    {
        var dialog = new MessageDialog("Delete?", "This can't be undone.", [new DialogButton("Cancel", "cancel", ""), new DialogButton("Delete", "delete", "danger")]);

        Assert.Equal(DoubleToken("WidthMessageDialog"), dialog.Width);
        var layout = Assert.IsType<StackPanel>(dialog.Content);
        Assert.Equal(ThicknessToken("DialogPadding"), layout.Margin);
    }

    [AvaloniaFact]
    public void Prompt_dialog_width_padding_and_button_gap_come_from_the_tokens()
    {
        var dialog = new PromptDialog("Rename", "Name", "Users", "Rename");

        Assert.Equal(DoubleToken("WidthPromptDialog"), dialog.Width);
        var layout = Assert.IsType<StackPanel>(dialog.Content);
        Assert.Equal(ThicknessToken("DialogPadding"), layout.Margin);
        var buttons = Assert.IsType<StackPanel>(layout.Children[^1]);
        Assert.Equal(ThicknessToken("PromptButtonsMargin"), buttons.Margin);
    }

    [AvaloniaFact]
    public void Command_palette_backdrop_uses_the_palette_brush()
    {
        var (window, _) = UiTestHelpers.ShowMainWindow();
        Assert.True(window.TryFindResource("CommandPaletteBackdropBrush", window.ActualThemeVariant, out var token));
        var expected = Assert.IsType<SolidColorBrush>(token);

        // The scrim is the token brush itself, not a copy of its colour: a literal in the markup would not match.
        Assert.Contains(window.GetVisualDescendants().OfType<Border>(), border => ReferenceEquals(border.Background, expected));
        window.Close();
    }
}
