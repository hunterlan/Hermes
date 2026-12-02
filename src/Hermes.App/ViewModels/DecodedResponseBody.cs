using Avalonia.Media.Imaging;

namespace Hermes.App.ViewModels;

/// <summary>What the response pane shows of a body, worked out off the UI thread by <see cref="ResponseContentDecoder"/>.</summary>
public sealed class DecodedResponseBody
{
    /// <summary>The body as text, or a note in its place (an image, or a body that wasn't saved).</summary>
    public required string RawText { get; init; }

    /// <summary>The text prettified; the raw text when it is too large, not JSON or XML, or an image.</summary>
    public required string PrettyText { get; init; }

    /// <summary>Syntax highlighting for the text: json, html, xml, javascript, css or text.</summary>
    public required string Language { get; init; }

    public required bool IsTooLargeForPretty { get; init; }

    /// <summary>True when the content type is an image other than SVG, which the Preview tab shows.</summary>
    public required bool IsImage { get; init; }

    /// <summary>The decoded image; null when the body isn't one, or isn't one the app can read.</summary>
    public Bitmap? PreviewImage { get; init; }
}
