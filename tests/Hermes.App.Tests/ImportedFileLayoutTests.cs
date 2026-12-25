using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Hermes.App.Controls;
using Hermes.App.ViewModels;
using Hermes.App.Views;
using Hermes.Core.Import;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>The warning next to an unconfirmed imported file can be seen and read, however narrow the composer is.</summary>
public class ImportedFileLayoutTests
{
    private const int MinimumWindowWidth = 900;
    private const int DefaultWindowWidth = 1440;
    private const double Tolerance = 0.5;

    private static readonly string ImportedPath = Path.GetFullPath(Path.Combine(Path.GetTempPath(),
        "dir-with-a-rather-long-name", "another-long-folder-name", "quarterly-report-final-version.txt"));

    [AvaloniaTheory]
    [InlineData(MinimumWindowWidth, ResponseLayout.Horizontal, "-F")]
    [InlineData(MinimumWindowWidth, ResponseLayout.Vertical, "-F")]
    [InlineData(DefaultWindowWidth, ResponseLayout.Horizontal, "-F")]
    [InlineData(MinimumWindowWidth, ResponseLayout.Horizontal, "--data-binary")]
    [InlineData(MinimumWindowWidth, ResponseLayout.Vertical, "--data-binary")]
    [InlineData(DefaultWindowWidth, ResponseLayout.Horizontal, "--data-binary")]
    public void The_tag_and_the_whole_path_are_visible(int windowWidth, ResponseLayout layout, string option)
    {
        var (window, viewModel) = UiTestHelpers.ShowMainWindow();
        var tab = (RequestTabViewModel)viewModel.Tabs.ActiveTab!;
        var previousLayout = tab.Response.Pane.IsSideBySide ? ResponseLayout.Horizontal : ResponseLayout.Vertical;
        try
        {
            window.Width = windowWidth;
            tab.Response.Pane.SetLayoutCommand.Execute(layout);
            var value = option == "-F" ? $"f=@{ImportedPath}" : $"@{ImportedPath}";
            tab.Body.Load(CurlParser.Parse($"curl https://example.com {option} '{value}'").Body);
            tab.Sections.RevealBody();
            UiTestHelpers.Pump();

            var body = window.GetVisualDescendants().OfType<RequestBodyView>().Single(view => view.IsEffectivelyVisible);
            var tag = body.GetVisualDescendants().OfType<IconTag>()
                .Single(control => control.IsEffectivelyVisible && control.Text == "Imported path");
            var path = body.GetVisualDescendants().OfType<TextBlock>().Single(block =>
                block.IsEffectivelyVisible && block.Text == ImportedPath && block.TextTrimming == Avalonia.Media.TextTrimming.None);

            AssertInside(tag);
            AssertInside(path);
            Assert.True(tag.Bounds.Width >= tag.DesiredSize.Width - Tolerance, "The tag is cut off.");
            Assert.True(path.Bounds.Width >= path.TextLayout.Width - Tolerance, "The path is cut off at the side.");
            Assert.True(path.Bounds.Height >= path.TextLayout.Height - Tolerance, "The path is cut off at the bottom.");
            // A path squeezed into one column makes a very tall row.
            Assert.True(path.Bounds.Width > body.Bounds.Width / 2, $"The path only has {path.Bounds.Width} px.");
        }
        finally
        {
            tab.Response.Pane.SetLayoutCommand.Execute(previousLayout);
            window.Close();
        }
    }

    /// <summary>
    /// Inside every ancestor up to the composer's scroll viewer, so nothing clips it at the sides; inside every
    /// ancestor below the scroll viewer's content at the bottom too, where scrolling doesn't help.
    /// </summary>
    private static void AssertInside(Control control)
    {
        var scrolls = false;
        foreach (var ancestor in control.GetVisualAncestors().OfType<Control>())
        {
            var topLeft = control.TranslatePoint(default, ancestor)!.Value;
            var area = new Rect(topLeft, control.Bounds.Size);
            var name = ancestor.GetType().Name;
            Assert.True(area.Left >= -Tolerance && area.Right <= ancestor.Bounds.Width + Tolerance,
                $"{control.GetType().Name} at {area} sticks out of the {name}, {ancestor.Bounds.Width} px wide.");
            scrolls |= ancestor is ScrollViewer;
            if (!scrolls)
            {
                Assert.True(area.Bottom <= ancestor.Bounds.Height + Tolerance,
                    $"{control.GetType().Name} at {area} sticks out below the {name}.");
            }
        }
    }
}
