using System.Text;
using Avalonia.Media.Imaging;
using Hermes.Core.Formatting;
using Hermes.Core.Models;
using SkiaSharp;

namespace Hermes.App.ViewModels;

/// <summary>Turns a response body into what the pane shows: text, its language, a prettified form or an image.</summary>
public static class ResponseContentDecoder
{
    /// <summary>Images with more pixels aren't previewed. A bitmap takes 4 bytes per pixel, so this is about 200 MB.</summary>
    public const long MaxPreviewPixels = 50_000_000;

    private const char ReplacementCharacter = '\uFFFD';

    /// <summary>
    /// Everything the pane shows of the body. It reads the body in full and may prettify megabytes, so it is meant to
    /// run off the UI thread; it touches no UI state.
    /// </summary>
    /// <param name="maxPrettyBytes">Larger bodies aren't prettified.</param>
    /// <param name="replacementText">Shown instead of the body, e.g. for a saved response whose body wasn't kept.</param>
    public static DecodedResponseBody DecodeForDisplay(ResponseModel response, long maxPrettyBytes, string? replacementText = null)
    {
        var contentType = response.ContentType ?? "";
        var isImage = contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && !contentType.Contains("svg");
        var isTooLargeForPretty = response.BodySize > maxPrettyBytes;
        var isTooLargeToPreview = isImage && IsTooLargeToPreview(response.Body);
        var rawText = isImage
            ? DescribeImage(contentType, response.BodySize, isTooLargeToPreview)
            : Decode(response);
        var language = DetectLanguage(contentType, rawText);
        return new DecodedResponseBody
        {
            RawText = replacementText ?? rawText,
            PrettyText = replacementText ?? (isTooLargeForPretty || isImage ? rawText : Prettify(rawText, language)),
            Language = language,
            IsTooLargeForPretty = isTooLargeForPretty,
            IsImage = isImage,
            PreviewImage = isImage && !isTooLargeToPreview ? TryDecodeImage(response.Body) : null,
        };
    }

    /// <summary>The body as text, in the response's charset; UTF-8 when it names none or one that is unknown.</summary>
    public static string Decode(ResponseModel response)
    {
        Encoding encoding = Encoding.UTF8;
        if (response.Charset is { Length: > 0 } charset)
        {
            try
            {
                encoding = Encoding.GetEncoding(charset.Trim('"'));
            }
            catch (ArgumentException)
            {
            }
        }
        var text = encoding.GetString(response.Body);
        // The limit can cut the last character in two; the half that is left isn't part of the text.
        return response.IsBodyTruncated ? text.TrimEnd(ReplacementCharacter) : text;
    }

    public static string DetectLanguage(string contentType, string body)
    {
        if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            return "json";
        }

        if (contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            return "html";
        }

        if (contentType.Contains("xml", StringComparison.OrdinalIgnoreCase))
        {
            return "xml";
        }

        if (contentType.Contains("javascript", StringComparison.OrdinalIgnoreCase))
        {
            return "javascript";
        }

        if (contentType.Contains("css", StringComparison.OrdinalIgnoreCase))
        {
            return "css";
        }

        // Servers often mislabel; sniff the body.
        var trimmed = body.AsSpan().TrimStart();
        if (trimmed.StartsWith("{") || trimmed.StartsWith("["))
        {
            return "json";
        }

        if (trimmed.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase))
        {
            return "html";
        }

        if (trimmed.StartsWith("<"))
        {
            return "xml";
        }

        return "text";
    }

    public static string Prettify(string text, string language)
    {
        switch (language)
        {
            case "json":
                return JsonFormatter.TryFormat(text, out var json) ? json : text;
            case "xml":
                return XmlFormatter.TryFormat(text, out var xml) ? xml : text;
            default:
                return text;
        }
    }

    private static string DescribeImage(string contentType, long size, bool isTooLargeToPreview)
    {
        var hint = isTooLargeToPreview ? "Image too large to preview. Save the response to a file to view it." : "Use Preview to view it.";
        return $"[{contentType} image, {ByteSizeText.Format(size)}. {hint}]";
    }

    /// <summary>
    /// Whether the image has more than <see cref="MaxPreviewPixels"/>. Reads only its header: decoding, also to a
    /// smaller size, can allocate the full bitmap first.
    /// </summary>
    private static bool IsTooLargeToPreview(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var codec = SKCodec.Create(stream);
        return codec is not null && (long)codec.Info.Width * codec.Info.Height > MaxPreviewPixels;
    }

    /// <summary>The image the bytes make, or null when they are not one the app can read.</summary>
    public static Bitmap? TryDecodeImage(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
