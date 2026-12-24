using System.Text;
using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

public class ResponseContentDecoderTests
{
    [Theory]
    [InlineData("application/json", "", "json")]
    [InlineData("text/html; charset=utf-8", "", "html")]
    [InlineData("application/atom+xml", "", "xml")]
    [InlineData("text/plain", "  {\"a\": 1}", "json")]
    [InlineData("text/plain", "<!doctype html><p>", "html")]
    [InlineData("text/plain", "<root/>", "xml")]
    [InlineData("text/plain", "hello", "text")]
    public void The_language_comes_from_the_content_type_then_the_body(string contentType, string body, string expected) =>
        Assert.Equal(expected, ResponseContentDecoder.DetectLanguage(contentType, body));

    [Fact]
    public void Json_is_prettified_and_text_is_left_alone()
    {
        Assert.Contains('\n', ResponseContentDecoder.Prettify("{\"a\":1}", "json"));
        Assert.Equal("{broken", ResponseContentDecoder.Prettify("{broken", "json"));
        Assert.Equal("plain", ResponseContentDecoder.Prettify("plain", "text"));
    }

    [Fact]
    public void Xml_with_a_doctype_is_shown_as_sent()
    {
        const string body = "<!DOCTYPE r [<!ENTITY x SYSTEM \"file:///etc/hosts\">]><r>&x;</r>";

        Assert.Equal("xml", ResponseContentDecoder.DetectLanguage("application/xml", body));
        Assert.Equal(body, ResponseContentDecoder.Prettify(body, "xml"));
    }

    [Fact]
    public void A_body_is_decoded_in_the_charset_the_response_names()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var latin1 = new ResponseModel { Charset = "iso-8859-1", Body = [0x63, 0x61, 0x66, 0xE9] };

        Assert.Equal("café", ResponseContentDecoder.Decode(latin1));
    }

    [Fact]
    public void An_unknown_charset_falls_back_to_utf8()
    {
        var response = new ResponseModel { Charset = "no-such-charset", Body = Encoding.UTF8.GetBytes("café") };

        Assert.Equal("café", ResponseContentDecoder.Decode(response));
    }

    /// <summary>A PNG that says it is 30000 x 30000 pixels in 100 bytes or so; its bitmap would take 3.6 GB.</summary>
    private const string HugePng =
        "iVBORw0KGgoAAAANSUhEUgAAdTAAAHUwAQAAAABOXMUXAAAAG0lEQVR4nO3BMQEAAADCoPVPbQ0PoAAAAODGAA6nAAG1dHxkAAAAAElFTkSuQmCC";

    private const string TwoByTwoPng = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACAQAAAABazTCJAAAADElEQVR4nGNoYGgAAAIEAQHNMi3gAAAAAElFTkSuQmCC";

    private static ResponseModel Png(string base64) => new() { ContentType = "image/png", Body = Convert.FromBase64String(base64) };

    [AvaloniaFact]
    public void An_image_with_huge_dimensions_is_not_decoded()
    {
        var body = ResponseContentDecoder.DecodeForDisplay(Png(HugePng), maxPrettyBytes: 1024);

        Assert.True(body.IsImage);
        Assert.Null(body.PreviewImage);
        Assert.Contains("Image too large to preview", body.RawText);
    }

    [AvaloniaFact]
    public void An_ordinary_image_is_previewed()
    {
        var body = ResponseContentDecoder.DecodeForDisplay(Png(TwoByTwoPng), maxPrettyBytes: 1024);

        using var image = Assert.IsType<Avalonia.Media.Imaging.Bitmap>(body.PreviewImage);
        Assert.Equal(2, image.PixelSize.Width);
        Assert.Contains("Use Preview", body.RawText);
    }

    /// <summary>A HEAD request and a saved image too large to keep have no body.</summary>
    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("not an image")]
    [InlineData("\u0089PNG")]
    public void An_image_type_without_an_image_in_the_body_has_no_preview(string content)
    {
        var response = new ResponseModel { ContentType = "image/png", Body = Encoding.Latin1.GetBytes(content) };

        var body = ResponseContentDecoder.DecodeForDisplay(response, maxPrettyBytes: 1024);

        Assert.True(body.IsImage);
        Assert.Null(body.PreviewImage);
        Assert.DoesNotContain("too large", body.RawText);
    }

    [Fact]
    public void A_character_cut_in_two_by_the_limit_is_left_out()
    {
        var cut = Encoding.UTF8.GetBytes("café")[..^1];

        Assert.Equal("caf", ResponseContentDecoder.Decode(new ResponseModel { Body = cut, IsBodyTruncated = true }));
        Assert.Equal("caf\uFFFD", ResponseContentDecoder.Decode(new ResponseModel { Body = cut }));
    }

    [Fact]
    public void Truncated_json_is_shown_as_it_came()
    {
        const string Cut = "{\"items\":[1,2,";
        var response = new ResponseModel { ContentType = "application/json", Body = Encoding.UTF8.GetBytes(Cut), IsBodyTruncated = true };

        Assert.Equal(Cut, ResponseContentDecoder.DecodeForDisplay(response, maxPrettyBytes: 1024).PrettyText);
    }

    [AvaloniaFact]
    public void Bytes_that_are_not_an_image_give_null() =>
        Assert.Null(ResponseContentDecoder.TryDecodeImage("not an image"u8.ToArray()));
}
