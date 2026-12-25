using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Hermes.Core.Headers;
using Hermes.Core.Models;
using Hermes.Core.Storage;
using Hermes.Core.Variables;

namespace Hermes.Core.Secrets;

/// <summary>
/// Makes the copy of a response that is saved to disk: cookie values and credential headers are masked, and so are the
/// request's secrets wherever they come back. Anything else is kept as received.
/// </summary>
public static class ResponseMasker
{
    private const string Mask = VariableScope.MaskedValue;

    /// <summary>Stands in for <see cref="Mask"/> in a body whose charset can't hold it.</summary>
    private const string AsciiMask = "******";

    private const string SetCookieHeader = "Set-Cookie";
    private const string ContentLengthHeader = "Content-Length";

    private static readonly string[] BinaryTypePrefixes = ["image/", "audio/", "video/", "font/"];

    private static readonly string[] TextSubtypes =
        ["json", "xml", "javascript", "ecmascript", "x-www-form-urlencoded", "yaml", "x-yaml", "csv", "x-ndjson", "graphql", "jwt"];

    // UTF-32 LE comes before UTF-16 LE, whose byte order mark its own starts with.
    private static readonly Encoding[] MarkedEncodings =
        [Encoding.UTF8, Encoding.UTF32, new UTF32Encoding(bigEndian: true, byteOrderMark: true), Encoding.Unicode, Encoding.BigEndianUnicode];

    /// <summary>
    /// A masked copy of <paramref name="response"/>, which itself is left as it is. A body with nothing to mask, and
    /// one that isn't text, is kept byte for byte.
    /// </summary>
    public static ResponseModel MaskForSaving(ResponseModel response, IEnumerable<string> secrets)
    {
        var values = secrets.ToList();
        var forms = SecretMasker.SearchForms(values.Concat(values.SelectMany(JsonEscaped)));
        var body = MaskBody(response, forms);
        return response with
        {
            Headers = response.Headers.Select(header => MaskHeader(header, forms, response.Body, body)).ToList(),
            Body = body,
            FinalUri = MaskUri(response.FinalUri, forms),
            Cookies = response.Cookies.Select(MaskCookie).ToList(),
        };
    }

    private static KeyValueItem MaskHeader(KeyValueItem header, IReadOnlyList<string> forms, byte[] received, byte[] saved)
    {
        string value;
        if (string.Equals(header.Key, SetCookieHeader, StringComparison.OrdinalIgnoreCase))
        {
            value = MaskSetCookie(header.Value);
        }
        else if (SensitiveHeaders.IsSensitiveName(header.Key))
        {
            value = ValueMask(header.Value);
        }
        else if (received.Length != saved.Length && string.Equals(header.Key, ContentLengthHeader, StringComparison.OrdinalIgnoreCase))
        {
            value = saved.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        else
        {
            value = SecretMasker.ReplaceForms(header.Value, forms);
        }

        return new KeyValueItem(header.Key, value);
    }

    /// <summary>
    /// The cookie's name with its value masked. The attributes are dropped: the cookie list has them, and a server can
    /// put a second cookie among them.
    /// </summary>
    private static string MaskSetCookie(string header)
    {
        var equals = header.IndexOf('=');
        return equals > 0 && !header.AsSpan(0, equals).Contains(';') ? $"{header[..equals]}={Mask}" : Mask;
    }

    private static string ValueMask(string value) => value.Length == 0 ? "" : Mask;

    private static ResponseCookie MaskCookie(ResponseCookie cookie) => new()
    {
        Name = cookie.Name,
        Value = ValueMask(cookie.Value),
        Domain = cookie.Domain,
        Path = cookie.Path,
        Expires = cookie.Expires,
        HttpOnly = cookie.HttpOnly,
        Secure = cookie.Secure,
    };

    private static Uri? MaskUri(Uri? uri, IReadOnlyList<string> forms)
    {
        if (uri is null)
        {
            return null;
        }

        var masked = SecretMasker.ReplaceForms(uri.OriginalString, forms);
        if (masked == uri.OriginalString)
        {
            return uri;
        }
        // A secret in the host leaves no valid address; then none is saved.
        return Uri.TryCreate(masked, UriKind.RelativeOrAbsolute, out var result) ? result : null;
    }

    /// <summary>The ways a JSON body can write a secret with quotes, backslashes, slashes or non-ASCII characters.</summary>
    private static IEnumerable<string> JsonEscaped(string secret)
    {
        var relaxed = JsonEncodedText.Encode(secret, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString();
        return [relaxed, relaxed.Replace("/", "\\/"), JsonEncodedText.Encode(secret).ToString()];
    }

    /// <summary>
    /// The body with the secrets replaced, byte by byte in the body's own encoding, so nothing around them changes. The
    /// same array when there is nothing to replace.
    /// </summary>
    private static byte[] MaskBody(ResponseModel response, IReadOnlyList<string> forms)
    {
        var body = response.Body;
        // A larger body isn't saved at all.
        if (forms.Count == 0 || body.Length == 0 || body.Length > SavedResponseStore.MaxBodyBytes || !IsText(response))
        {
            return body;
        }

        var marked = MarkedEncoding(body);
        var named = marked ?? NamedEncoding(response.Charset);
        // With an unknown charset only what is the same in every ASCII-based one is safe to search for and write.
        var encoding = named ?? (string.IsNullOrEmpty(response.Charset) ? Encoding.UTF8 : Encoding.ASCII);
        var needles = forms
            .Select(form => new { Text = form, Bytes = encoding.GetBytes(form) })
            // A character the charset lacks encodes as '?', which would match other text.
            .Where(needle => encoding.GetString(needle.Bytes) == needle.Text)
            .Select(needle => needle.Bytes)
            .ToList();
        var mask = encoding.GetBytes(encoding.GetString(encoding.GetBytes(Mask)) == Mask ? Mask : AsciiMask);
        return Replace(body, needles, mask, CodeUnitSize(encoding));
    }

    private static byte[] Replace(byte[] body, IReadOnlyList<byte[]> needles, byte[] mask, int unitSize)
    {
        // Skipping to the bytes a secret can start with keeps a large body quick: this runs on the UI thread.
        var starts = SearchValues.Create(needles.Select(needle => needle[0]).Distinct().ToArray());
        MemoryStream? masked = null;
        var copied = 0;
        var position = 0;
        while (position < body.Length)
        {
            var skipped = body.AsSpan(position).IndexOfAny(starts);
            if (skipped < 0)
            {
                break;
            }

            position += skipped;
            var length = position % unitSize == 0 ? MatchLength(body.AsSpan(position), needles) : 0;
            if (length == 0)
            {
                position++;
                continue;
            }
            masked ??= new MemoryStream(body.Length);
            masked.Write(body, copied, position - copied);
            masked.Write(mask);
            position += length;
            copied = position;
        }
        if (masked is null)
        {
            return body;
        }

        masked.Write(body, copied, body.Length - copied);
        return masked.ToArray();
    }

    private static int MatchLength(ReadOnlySpan<byte> rest, IReadOnlyList<byte[]> needles)
    {
        foreach (var needle in needles)
        {
            if (rest.StartsWith(needle))
            {
                return needle.Length;
            }
        }

        return 0;
    }

    /// <summary>By its content type, or for one that says nothing, by being UTF-8 without zero bytes.</summary>
    private static bool IsText(ResponseModel response)
    {
        var type = response.ContentType?.Trim().ToLowerInvariant() ?? "";
        var subtype = type[(type.IndexOf('/') + 1)..];
        if (type.StartsWith("text/", StringComparison.Ordinal)
            || TextSubtypes.Any(text => subtype == text || subtype.EndsWith("+" + text, StringComparison.Ordinal)))
        {
            return true;
        }

        if (BinaryTypePrefixes.Any(prefix => type.StartsWith(prefix, StringComparison.Ordinal)))
        {
            return false;
        }

        return !string.IsNullOrEmpty(response.Charset) || MarkedEncoding(response.Body) is not null
            || (!response.Body.AsSpan().Contains((byte)0) && Utf8.IsValid(response.Body));
    }

    private static Encoding? MarkedEncoding(byte[] body) =>
        MarkedEncodings.FirstOrDefault(encoding => body.AsSpan().StartsWith(encoding.Preamble));

    private static Encoding? NamedEncoding(string? charset)
    {
        if (string.IsNullOrEmpty(charset))
        {
            return null;
        }

        try
        {
            return Encoding.GetEncoding(charset.Trim('"'));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static int CodeUnitSize(Encoding encoding) => encoding switch
    {
        UnicodeEncoding => sizeof(char),
        UTF32Encoding => sizeof(int),
        _ => 1,
    };
}
