using Avalonia.Controls;

namespace Hermes.App.Views;

/// <summary>
/// What a Headers section shows when its preview hit a bug: the headline, the facts and the collapsed details with
/// Copy details. Its data context is the failure; without one it is hidden.
/// </summary>
public partial class PreviewFailureView : UserControl
{
    public PreviewFailureView() => InitializeComponent();
}
