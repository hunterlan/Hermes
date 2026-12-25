using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Requests;
using Hermes.Core.Variables;

namespace Hermes.Core.Tests;

public class UnresolvedVariableFinderTests
{
    private static RequestContext ContextWith(params Variable[] variables) =>
        new() { Environment = new EnvironmentModel { Variables = [.. variables] } };

    [Fact]
    public void Finds_nothing_when_every_variable_has_a_value()
    {
        var request = new HttpRequestModel { Url = "{{base}}/items" };

        Assert.Empty(UnresolvedVariableFinder.Find(request, ContextWith(new Variable("base", "http://x"))));
    }

    [Fact]
    public void Finds_unknown_variables_once_each_in_the_order_of_use()
    {
        var request = new HttpRequestModel { Url = "{{base}}/{{id}}/{{base}}" };

        Assert.Equal(["base", "id"], UnresolvedVariableFinder.Find(request, RequestContext.Empty));
    }

    [Fact]
    public void A_variable_with_an_empty_value_counts_as_unresolved()
    {
        var request = new HttpRequestModel { Url = "http://x/{{empty}}" };

        Assert.Equal(["empty"], UnresolvedVariableFinder.Find(request, ContextWith(new Variable("empty", ""))));
    }

    [Fact]
    public void Finds_cyclic_nested_and_cut_off_references()
    {
        var request = new HttpRequestModel { Url = "http://x/{{a}}/{{outer}}/{{big}}{{big}}" };
        var context = ContextWith(
            new Variable("a", "{{b}}"), new Variable("b", "{{a}}"), new Variable("outer", "{{missing}}"),
            new Variable("big", new string('x', VariableResolver.MaxExpandedLength)));

        Assert.Equal(["a", "missing", "big"], UnresolvedVariableFinder.Find(request, context));
    }

    [Fact]
    public void Dynamic_variables_are_not_unresolved()
    {
        var request = new HttpRequestModel { Url = "http://x/{{$guid}}" };

        Assert.Empty(UnresolvedVariableFinder.Find(request, RequestContext.Empty));
    }

    [Fact]
    public void Looks_in_path_variables_headers_and_the_body_of_the_active_mode()
    {
        var request = new HttpRequestModel
        {
            Url = "http://x/:id",
            PathVariables = [new("id", "{{inPath}}")],
            Headers = [new("X-{{inHeaderKey}}", "{{inHeaderValue}}"), new("X-Off", "{{inDisabledHeader}}", enabled: false)],
            Body = new RequestBody
            {
                Mode = BodyMode.UrlEncoded,
                Raw = "{{inInactiveRaw}}",
                UrlEncoded = [new("a", "{{inForm}}"), new("b", "{{inDisabledForm}}", enabled: false)],
            },
        };

        Assert.Equal(["inPath", "inHeaderKey", "inHeaderValue", "inForm"], UnresolvedVariableFinder.Find(request, RequestContext.Empty));
    }

    [Fact]
    public void Looks_in_the_raw_body_when_the_mode_is_raw()
    {
        var request = new HttpRequestModel { Url = "http://x", Body = new RequestBody { Mode = BodyMode.Raw, Raw = "{\"a\":\"{{token}}\"}" } };

        Assert.Equal(["token"], UnresolvedVariableFinder.Find(request, RequestContext.Empty));
    }

    private static HttpRequestModel RequestWith(AuthConfig auth) => new() { Url = "http://x", Auth = auth };

    private static AuthConfig Bearer(string token) => new() { Type = AuthType.Bearer, Bearer = new BearerAuth { Token = token } };

    public static TheoryData<AuthConfig, string[]> AuthFieldsOfEachType() => new()
    {
        { new AuthConfig { Type = AuthType.Basic, Basic = new BasicAuth { Username = "{{user}}", Password = "{{pass}}" } }, ["user", "pass"] },
        { Bearer("{{token}}"), ["token"] },
        {
            new AuthConfig { Type = AuthType.ApiKey, ApiKey = new ApiKeyAuth { Key = "{{keyName}}", Value = "{{keyValue}}", AddTo = ApiKeyLocation.Query } },
            ["keyName", "keyValue"]
        },
        {
            new AuthConfig { Type = AuthType.OAuth2, OAuth2 = new OAuth2Auth { AccessToken = "{{access}}", HeaderPrefix = "{{prefix}}" } },
            ["access", "prefix"]
        },
    };

    [Theory]
    [MemberData(nameof(AuthFieldsOfEachType))]
    public void Finds_variables_in_every_field_the_auth_type_sends(AuthConfig auth, string[] expected)
    {
        Assert.Equal(expected, UnresolvedVariableFinder.Find(RequestWith(auth), RequestContext.Empty));
    }

    [Fact]
    public void An_auth_variable_with_an_empty_value_counts_as_unresolved()
    {
        Assert.Equal(["token"], UnresolvedVariableFinder.Find(RequestWith(Bearer("{{token}}")), ContextWith(new Variable("token", ""))));
    }

    [Fact]
    public void A_blank_auth_field_without_a_variable_is_not_a_finding()
    {
        Assert.Empty(UnresolvedVariableFinder.Find(RequestWith(Bearer("")), RequestContext.Empty));
    }

    [Fact]
    public void Ignores_an_auth_that_sends_nothing()
    {
        var unnamedKey = new AuthConfig { Type = AuthType.ApiKey, ApiKey = new ApiKeyAuth { Key = "", Value = "{{value}}" } };
        var noToken = new AuthConfig { Type = AuthType.OAuth2, OAuth2 = new OAuth2Auth { AccessToken = "", HeaderPrefix = "{{prefix}}" } };

        Assert.Empty(UnresolvedVariableFinder.Find(RequestWith(unnamedKey), RequestContext.Empty));
        Assert.Empty(UnresolvedVariableFinder.Find(RequestWith(noToken), RequestContext.Empty));
    }

    [Fact]
    public void Ignores_the_fields_of_auth_types_that_are_not_active()
    {
        var auth = Bearer("ok");
        auth.Basic = new BasicAuth { Username = "{{inBasic}}", Password = "{{inBasic2}}" };
        auth.ApiKey = new ApiKeyAuth { Key = "{{inKey}}", Value = "{{inKeyValue}}" };
        auth.OAuth2 = new OAuth2Auth { AccessToken = "{{inOAuth}}" };

        Assert.Empty(UnresolvedVariableFinder.Find(RequestWith(auth), RequestContext.Empty));
    }

    [Fact]
    public void Ignores_the_oauth2_fields_used_only_to_fetch_a_token()
    {
        var auth = new AuthConfig
        {
            Type = AuthType.OAuth2,
            OAuth2 = new OAuth2Auth
            {
                AccessToken = "token",
                ClientId = "{{clientId}}",
                ClientSecret = "{{secret}}",
                AccessTokenUrl = "{{tokenUrl}}",
                AuthUrl = "{{authUrl}}",
                Scope = "{{scope}}",
                Username = "{{u}}",
                Password = "{{p}}",
            },
        };

        Assert.Empty(UnresolvedVariableFinder.Find(RequestWith(auth), RequestContext.Empty));
    }

    [Fact]
    public void Looks_in_auth_inherited_from_a_folder_or_the_collection()
    {
        var folder = new FolderModel { Auth = Bearer("{{folderToken}}") };
        var inFolder = new RequestContext { Folders = [folder] };
        var inCollection = new RequestContext { Collection = new CollectionModel { Auth = Bearer("{{collectionToken}}") } };

        Assert.Equal(["folderToken"], UnresolvedVariableFinder.Find(RequestWith(AuthConfig.Inherit()), inFolder));
        Assert.Equal(["collectionToken"], UnresolvedVariableFinder.Find(RequestWith(AuthConfig.Inherit()), inCollection));
    }

    [Fact]
    public void Ignores_outer_auth_that_inherited_no_auth_hides()
    {
        var folder = new FolderModel { Auth = AuthConfig.NoAuth() };
        var context = new RequestContext { Folders = [folder], Collection = new CollectionModel { Auth = Bearer("{{collectionToken}}") } };

        Assert.Empty(UnresolvedVariableFinder.Find(RequestWith(AuthConfig.Inherit()), context));
    }

    [Fact]
    public void Ignores_auth_replaced_by_the_requests_own_header()
    {
        var request = RequestWith(Bearer("{{token}}"));
        request.Headers = [new("Authorization", "Bearer typed")];

        Assert.Empty(UnresolvedVariableFinder.Find(request, RequestContext.Empty));
    }

    [Fact]
    public void Dynamic_variables_in_auth_are_not_unresolved()
    {
        Assert.Empty(UnresolvedVariableFinder.Find(RequestWith(Bearer("{{$guid}}")), RequestContext.Empty));
    }

    [Fact]
    public void Reports_an_auth_variable_used_elsewhere_once_in_the_existing_order()
    {
        var request = new HttpRequestModel { Url = "http://x/{{b}}", Auth = Bearer("{{a}} {{b}}") };

        Assert.Equal(["b", "a"], UnresolvedVariableFinder.Find(request, RequestContext.Empty));
    }

    [Fact]
    public void Looks_in_the_binary_file_path_only_when_the_mode_is_binary()
    {
        var binary = new HttpRequestModel { Url = "http://x", Body = new RequestBody { Mode = BodyMode.Binary, BinaryFilePath = "{{dir}}/a.bin" } };
        var raw = new HttpRequestModel { Url = "http://x", Body = new RequestBody { Mode = BodyMode.Raw, BinaryFilePath = "{{dir}}/a.bin" } };

        Assert.Equal(["dir"], UnresolvedVariableFinder.Find(binary, RequestContext.Empty));
        Assert.Empty(UnresolvedVariableFinder.Find(raw, RequestContext.Empty));
    }

    [Fact]
    public void Looks_in_the_method_and_reports_the_name_as_typed()
    {
        var request = new HttpRequestModel { Url = "http://x", Method = "{{verb}}" };

        Assert.Equal(["verb"], UnresolvedVariableFinder.Find(request, RequestContext.Empty));
    }

    [Fact]
    public void Every_field_an_auth_type_sends_is_checked()
    {
        // Each field the applier reads from SentAuthFields must be in All, which the finder checks.
        var fieldProperties = typeof(SentAuthFields).GetProperties().Where(p => p.PropertyType == typeof(string)).ToList();
        var fields = new SentAuthFields("a", "b", "c", "d", "e", "f");

        Assert.Equal(fieldProperties.Count, fields.All.Count());
    }
}
