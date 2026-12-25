using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Requests;
using Hermes.Core.Variables;

namespace Hermes.Core.Tests;

/// <summary>
/// The masked copy of a request shows what was sent, dynamic values (<c>{{$guid}}</c>, ...) included, with only the
/// secrets replaced. None of the values the secrets used may show up anywhere else in it.
/// </summary>
public class MaskedCopyTests
{
    private const string Mask = VariableScope.MaskedValue;

    private static Variable Secret(string key, string value) => new(key, value) { Type = VariableType.Secret };

    private static RequestContext With(params Variable[] variables) =>
        new() { Environment = new EnvironmentModel { Variables = [.. variables] } };

    private static HttpRequestModel Request(AuthConfig auth, string url = "https://api.test/{{$guid}}") => new()
    {
        Method = "POST",
        Url = url,
        Headers = [new KeyValueItem("X-Request-Id", "{{$guid}}")],
        Body = new RequestBody { Mode = BodyMode.Raw, Raw = "id={{$guid}}&again={{$guid}}" },
        Auth = auth,
    };

    public static TheoryData<string> AuthKinds => ["basic", "bearer", "apiKeyHeader", "apiKeyQuery", "oauth2"];

    private static AuthConfig Auth(string kind) => kind switch
    {
        "basic" => new AuthConfig { Type = AuthType.Basic, Basic = { Username = "u-{{$guid}}", Password = "{{$guid}}" } },
        "bearer" => new AuthConfig { Type = AuthType.Bearer, Bearer = { Token = "{{$guid}}" } },
        "apiKeyHeader" => new AuthConfig { Type = AuthType.ApiKey, ApiKey = { Key = "X-Key", Value = "{{$guid}}" } },
        "apiKeyQuery" => new AuthConfig { Type = AuthType.ApiKey, ApiKey = { Key = "key", Value = "{{$guid}}", AddTo = ApiKeyLocation.Query } },
        _ => new AuthConfig { Type = AuthType.OAuth2, OAuth2 = { AccessToken = "{{$guid}}" } },
    };

    [Theory]
    [MemberData(nameof(AuthKinds))]
    public void A_dynamic_credential_does_not_shift_the_values_after_it(string kind)
    {
        var (sent, masked) = RequestPreparer.PrepareWithMasked(Request(Auth(kind)), RequestContext.Empty);

        Assert.Equal(sent.RawBody, masked.RawBody);
        Assert.Equal(sent.GetHeader("X-Request-Id"), masked.GetHeader("X-Request-Id"));
        Assert.Equal(sent.Url.Split('?')[0], masked.Url.Split('?')[0]);
        // The credential is masked where it was used.
        var credential = sent.GetHeader("Authorization") ?? sent.GetHeader("X-Key") ?? sent.Url.Split('?')[1];
        var shown = masked.GetHeader("Authorization") ?? masked.GetHeader("X-Key") ?? masked.Url.Split('?')[1];
        Assert.NotEqual(credential, shown);
        Assert.DoesNotContain(credential[^36..], RawRequestFormatter.Format(masked));
    }

    [Fact]
    public void A_secret_variable_with_a_dynamic_value_does_not_shift_the_values_after_it()
    {
        var request = Request(AuthConfig.NoAuth(), "https://api.test/{{key}}/{{$guid}}");

        var (sent, masked) = RequestPreparer.PrepareWithMasked(request, With(Secret("key", "k-{{$guid}}")));

        Assert.Equal(sent.RawBody, masked.RawBody);
        Assert.Equal(sent.GetHeader("X-Request-Id"), masked.GetHeader("X-Request-Id"));
        var parts = new Uri(sent.Url).AbsolutePath.Split('/');
        Assert.StartsWith("k-", parts[1]);
        Assert.Equal($"https://api.test/{Mask}/{parts[2]}", masked.Url);
    }

    [Fact]
    public void A_secret_and_an_ordinary_variable_in_one_field_keep_their_own_dynamic_values()
    {
        var request = new HttpRequestModel
        {
            Url = "https://api.test/",
            Body = new RequestBody { Mode = BodyMode.Raw, Raw = "{{key}} {{plain}} {{$guid}}" },
        };

        var (sent, masked) = RequestPreparer.PrepareWithMasked(request, With(Secret("key", "{{$guid}}"), new Variable("plain", "{{$guid}}")));

        var parts = sent.RawBody.Split(' ');
        Assert.Equal(3, parts.Distinct().Count());
        Assert.Equal($"{Mask} {parts[1]} {parts[2]}", masked.RawBody);
    }

    [Fact]
    public void A_secret_made_of_other_secrets_is_masked_once()
    {
        var request = new HttpRequestModel { Url = "https://api.test/", Headers = [new KeyValueItem("X-Key", "<{{outer}}>")] };

        var (sent, masked) = RequestPreparer.PrepareWithMasked(request, With(Secret("outer", "a{{inner}}b{{plain}}"), Secret("inner", "in"), new Variable("plain", "p")));

        Assert.Equal("<ainbp>", sent.GetHeader("X-Key"));
        Assert.Equal($"<{Mask}>", masked.GetHeader("X-Key"));
    }

    [Fact]
    public void A_secret_reached_through_an_ordinary_variable_is_masked()
    {
        var request = new HttpRequestModel { Url = "https://api.test/", Headers = [new KeyValueItem("X-Key", "{{plain}}")] };

        var (_, masked) = RequestPreparer.PrepareWithMasked(request, With(new Variable("plain", "id:{{key}}!"), Secret("key", "abc")));

        Assert.Equal($"id:{Mask}!", masked.GetHeader("X-Key"));
    }

    [Fact]
    public void A_variable_picked_by_the_value_of_a_secret_is_masked()
    {
        var request = new HttpRequestModel { Url = "https://api.test/", Headers = [new KeyValueItem("X-Key", "{{key-{{which}}}} {{none-{{which}}}}")] };

        var (sent, masked) = RequestPreparer.PrepareWithMasked(request, With(Secret("which", "live"), new Variable("key-live", "value-of-live")));

        Assert.Equal("value-of-live {{none-live}}", sent.GetHeader("X-Key"));
        Assert.DoesNotContain("live", masked.GetHeader("X-Key"));
    }

    [Fact]
    public void An_auth_header_that_was_not_sent_is_not_in_the_copy()
    {
        var auth = new AuthConfig { Type = AuthType.OAuth2, OAuth2 = { AccessToken = "{{token}}" } };

        var (sent, masked) = RequestPreparer.PrepareWithMasked(Request(auth), With(Secret("token", "")));

        Assert.Null(sent.GetHeader("Authorization"));
        Assert.Null(masked.GetHeader("Authorization"));
    }

    [Fact]
    public void A_secret_that_refers_to_itself_stays_as_written_like_in_the_sent_request()
    {
        var request = new HttpRequestModel { Url = "https://api.test/", Headers = [new KeyValueItem("X-Key", "{{loop}}")] };

        var (sent, masked) = RequestPreparer.PrepareWithMasked(request, With(Secret("loop", "a{{loop}}")));

        Assert.Equal("{{loop}}", sent.GetHeader("X-Key"));
        Assert.Equal("{{loop}}", masked.GetHeader("X-Key"));
    }
}
