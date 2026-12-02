using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Hermes.App.Views.Dialogs;

/// <summary>Asks for a single line of text; returns null when cancelled.</summary>
public sealed class PromptDialog : Window
{
    private readonly TextBox _input;

    public PromptDialog() : this("", "", "", "OK") { }

    public PromptDialog(string title, string label, string initial, string okText)
    {
        Title = title;
        Width = (double)this.FindResource("WidthPromptDialog")!;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _input = new TextBox { Text = initial };
        var ok = new Button { Content = okText, IsDefault = true };
        ok.Classes.Add("accent");
        ok.Click += (_, _) => Submit();
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        cancel.Click += (_, _) => Close(null);

        var titleText = new TextBlock { Text = title, FontWeight = FontWeight.SemiBold };
        titleText.Bind(TextBlock.FontSizeProperty, this.GetResourceObservable("FontSizeTitle"));

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = (Thickness)this.FindResource("PromptButtonsMargin")!,
            Children = { cancel, ok },
        };
        buttonPanel.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("Spacing8"));

        var layout = new StackPanel
        {
            Margin = (Thickness)this.FindResource("DialogPadding")!,
            Children =
            {
                titleText,
                new TextBlock { Text = label, Classes = { "secondary" } },
                _input,
                buttonPanel,
            },
        };
        layout.Bind(StackPanel.SpacingProperty, this.GetResourceObservable("Spacing10"));
        Content = layout;
        _input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Submit();
        };
        Opened += (_, _) =>
        {
            _input.Focus();
            _input.SelectAll();
        };
    }

    private void Submit()
    {
        var text = _input.Text?.Trim();
        if (!string.IsNullOrEmpty(text))
            Close(text);
    }
}
