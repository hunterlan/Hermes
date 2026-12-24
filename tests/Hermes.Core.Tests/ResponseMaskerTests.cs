using System.Text;
using System.Text.Json;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Requests;
using Hermes.Core.Secrets;
using Hermes.Core.Serialization;

namespace Hermes.Core.Tests;

public class ResponseMaskerTests
{
    private const string Secret = "s3cret-value";
    private const string Mask = "••••••";

    private static ResponseModel Response(byte[] body, string? contentType = "application/json", string? charset = null) =>
        new() { Body = body, ContentType = contentType, Charset = charset };

    private static ResponseModel Masked(ResponseModel response, params string[] secrets) =>
        ResponseMasker.MaskForSaving(response, secrets);

    [Fact]
    public void Cookie_values_and_credential_headers_are_masked_and_the_response_is_left_alone()
    {
        var response = new ResponseModel
        {
            StatusCode = 200,
            ReasonPhrase = "OK",
            HttpVersion = "HTTP/1.1",
            HeadersSize = 100,
            TotalTime = TimeSpan.FromSeconds(1),
            TimeToFirstByte = TimeSpan.FromMilliseconds(5),
            Headers =
            [
                new("Set-Cookie", "session=abc123; Path=/; HttpOnly"),
                new("Set-Cookie", "a=1; Path=/, b=hidden2"),
                new("set-cookie", "nameless-secret"),
                new("Authorization", "Bearer fresh-token"),
                new("X-Api-Key", "fresh-key"),
                new("Server", "test"),
            ],
            Cookies = [new ResponseCookie { Name = "session", Value = "abc123", Path = "/", HttpOnly = true, Secure = true }],
        };

        var saved = Masked(response);

        Assert.Equal(
            [$"session={Mask}", $"a={Mask}", Mask, Mask, Mask, "test"],
            saved.Headers.Select(header => header.Value));
        var cookie = Assert.Single(saved.Cookies);
        Assert.Equal(("session", Mask, "/", true, true), (cookie.Name, cookie.Value, cookie.Path, cookie.HttpOnly, cookie.Secure));
        Assert.Equal((200, "OK", "HTTP/1.1", 100L), (saved.StatusCode, saved.ReasonPhrase, saved.HttpVersion, saved.HeadersSize));
        Assert.Equal((response.TotalTime, response.TimeToFirstByte), (saved.TotalTime, saved.TimeToFirstByte));
        Assert.Equal("session=abc123; Path=/; HttpOnly", response.Headers[0].Value);
        Assert.Equal("abc123", response.Cookies[0].Value);
    }

    [Fact]
    public void Secrets_are_masked_in_the_body_headers_address_and_content_length()
    {
        var body = Encoding.UTF8.GetBytes($"{{\"token\":\"{Secret}\",\"name\":\"Zoë\"}}");
        var response = new ResponseModel
        {
            Body = body,
            ContentType = "application/json",
            Headers = [new("Location", $"https://example.test/cb?token={Secret}"), new("Content-Length", $"{body.Length}")],
            FinalUri = new Uri($"https://example.test/?key={Secret}&page=2"),
        };

        var saved = Masked(response, Secret);

        Assert.Equal($"{{\"token\":\"{Mask}\",\"name\":\"Zoë\"}}", Encoding.UTF8.GetString(saved.Body));
        Assert.Equal($"https://example.test/cb?token={Mask}", saved.Headers[0].Value);
        Assert.Equal($"{saved.Body.Length}", saved.Headers[1].Value);
        Assert.Equal($"https://example.test/?key={Mask}&page=2", saved.FinalUri!.OriginalString);
        Assert.Equal(body, response.Body);
        Assert.Contains(Secret, response.FinalUri!.OriginalString);
    }

    [Theory]
    [InlineData("pa\"ss\\word")]
    [InlineData("pass/word")]
    [InlineData("pässwörd")]
    public void A_secret_escaped_in_json_is_masked(string secret)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(secret, HermesJsonContext.Default.Options.GetTypeInfo(typeof(string)));

        var saved = Masked(Response(body), secret);

        Assert.Equal($"\"{Mask}\"", Encoding.UTF8.GetString(saved.Body));
    }

    [Theory]
    [InlineData("utf-16", "utf-16", false)]
    [InlineData("utf-16BE", "utf-16BE", false)]
    [InlineData("utf-16BE", null, true)]
    [InlineData("utf-32", "utf-32", false)]
    [InlineData("utf-8", null, true)]
    public void A_body_in_another_encoding_keeps_it(string encodingName, string? charset, bool byteOrderMark)
    {
        var encoding = Encoding.GetEncoding(encodingName);
        byte[] Bytes(string text) => [.. byteOrderMark ? encoding.GetPreamble() : [], .. encoding.GetBytes(text)];

        var saved = Masked(Response(Bytes($"é {Secret} é"), "text/plain", charset), Secret);

        Assert.Equal(Bytes($"é {Mask} é"), saved.Body);
    }

    [Theory]
    [InlineData("iso-8859-1")]
    [InlineData("us-ascii")]
    [InlineData("windows-1251")]
    public void A_charset_without_the_mask_gets_an_ascii_one_and_other_bytes_stay(string charset)
    {
        byte[] body = [0xE9, (byte)' ', .. Encoding.ASCII.GetBytes(Secret), (byte)' ', 0xFF];

        var saved = Masked(Response(body, "text/plain", charset), Secret, "пароль-ü");

        Assert.Equal([0xE9, (byte)' ', .. "******"u8, (byte)' ', 0xFF], saved.Body);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("text/html")]
    [InlineData(null)]
    public void A_body_with_nothing_to_mask_is_kept_byte_for_byte(string? contentType)
    {
        byte[] body = [0xEF, 0xBB, 0xBF, (byte)'a', 0xC3, 0x28, 0];

        var saved = Masked(Response(body, contentType), Secret);

        Assert.Same(body, saved.Body);
    }

    [Theory]
    [InlineData("image/png")]
    [InlineData("application/zip")]
    [InlineData("application/octet-stream")]
    [InlineData("application/vnd.openxmlformats-officedocument.wordprocessingml.document")]
    [InlineData(null)]
    public void A_binary_body_is_not_touched(string? contentType)
    {
        byte[] body = [0x50, 0x4B, 0, 0xFF, .. Encoding.ASCII.GetBytes(Secret), 0];

        var saved = Masked(Response(body, contentType), Secret);

        Assert.Same(body, saved.Body);
    }

    [Theory]
    [InlineData("application/problem+json")]
    [InlineData("image/svg+xml")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("application/octet-stream")]
    [InlineData(null)]
    public void A_text_body_is_masked_whatever_it_is_called(string? contentType)
    {
        var saved = Masked(Response(Encoding.UTF8.GetBytes($"t={Secret}"), contentType), Secret);

        Assert.Equal($"t={Mask}", Encoding.UTF8.GetString(saved.Body));
    }

    [Fact]
    public void Secrets_shorter_than_four_characters_are_not_masked()
    {
        var saved = Masked(Response("abc abcd"u8.ToArray()), "abc", "abcd");

        Assert.Equal($"abc {Mask}", Encoding.UTF8.GetString(saved.Body));
    }

    [Fact]
    public void The_secrets_of_a_request_include_its_credentials_as_sent()
    {
        var request = new HttpRequestModel
        {
            Url = "https://example.test",
            Auth = new AuthConfig { Type = AuthType.Basic, Basic = { Username = "ann", Password = "hunter2" } },
            Headers = [new("X-Api-Key", "typed-by-hand")],
        };

        var secrets = RequestPreparer.PrepareWithMasked(request, RequestContext.Empty).SecretValues;

        Assert.Contains("hunter2", secrets);
        Assert.Contains(Convert.ToBase64String("ann:hunter2"u8), secrets);
        Assert.Contains("typed-by-hand", secrets);
    }
}
