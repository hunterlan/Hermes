using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Hermes.App.Views.Dialogs;

/// <summary>Simple modal with a message and buttons; returns the id of the clicked button.</summary>
public sealed class MessageDialog : Window
{
    public MessageDialog() : this("", "", [new DialogButton("OK", "ok", "accent")]) { }

    /// <param name="buttons">The buttons, in order; each one's <see cref="DialogButton.Id"/> is the result when it is clicked.</param>
    public MessageDialog(string title, string message, IEnumerable<DialogButton> buttons)
    {
        Title = title;
        Width = (double)this.FindResource("WidthMessageDialog")!;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttonPanel.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("Spacing8"));
        foreach (var (label, id, cls) in buttons)
        {
            var button = new Button { Content = label };
            if (cls.Length > 0)
            {
                button.Classes.Add(cls);
            }

            button.Click += (_, _) => Close(id);
            buttonPanel.Children.Add(button);
        }

        var titleText = new TextBlock { Text = title, FontWeight = FontWeight.SemiBold };
        titleText.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FontSizeTitle"));

        // A long message (a list of files) scrolls, so the buttons stay on screen.
        var messageArea = new ScrollViewer { Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap } };
        messageArea.Bind(ScrollViewer.MaxHeightProperty, this.GetResourceObservable("DialogMessageMaxHeight"));

        var layout = new StackPanel
        {
            Margin = (Thickness)this.FindResource("DialogPadding")!,
            Children =
            {
                titleText,
                messageArea,
                buttonPanel,
            },
        };
        layout.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("Spacing14"));
        Content = layout;
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape)
            {
                Close("cancel");
            }
        };
    }
}
