using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Hermes.Core.Variables;

namespace Hermes.App.Controls;

/// <summary>Colours each <c>{{variable}}</c> in an editor line by whether the scope can resolve it.</summary>
internal sealed class VariableColorizer : DocumentColorizingTransformer
{
    public VariableScope? Scope { get; set; }

    public IBrush Resolved { get; set; } = Brushes.Orange;

    public IBrush ResolvedBackground { get; set; } = Brushes.Transparent;

    public IBrush Unresolved { get; set; } = Brushes.Red;

    public IBrush UnresolvedBackground { get; set; } = Brushes.Transparent;

    protected override void ColorizeLine(DocumentLine line)
    {
        var text = CurrentContext.Document.GetText(line);
        foreach (var match in VariableResolver.FindVariables(text))
        {
            var ok = VariableResolver.CanResolve(match.Name, Scope ?? VariableScope.Empty);
            ChangeLinePart(line.Offset + match.Start, line.Offset + match.Start + match.Length, element =>
            {
                element.TextRunProperties.SetForegroundBrush(ok ? Resolved : Unresolved);
                element.BackgroundBrush = ok ? ResolvedBackground : UnresolvedBackground;
            });
        }
    }
}
