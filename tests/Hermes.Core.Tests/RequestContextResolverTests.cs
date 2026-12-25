using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Requests;

namespace Hermes.Core.Tests;

public sealed class RequestContextResolverTests
{
    private static EnvironmentModel EnvironmentWith(string name, string key, string value) =>
        new() { Name = name, Variables = [new Variable { Key = key, Value = value }] };

    [Fact]
    public void The_environment_beats_the_collection_and_the_collection_beats_the_globals()
    {
        var context = new RequestContext
        {
            Globals = EnvironmentWith("Globals", "level", "globals"),
            Collection = new CollectionModel { Name = "C", Variables = [new Variable { Key = "level", Value = "collection" }, new Variable { Key = "only", Value = "collection" }] },
            Environment = EnvironmentWith("Env", "level", "environment"),
        };

        var scope = RequestContextResolver.BuildScope(context);

        Assert.True(scope.TryGet("level", out var level));
        Assert.Equal("environment", level);
        Assert.True(scope.TryGet("only", out var only));
        Assert.Equal("collection", only);
        Assert.Empty(RequestContextResolver.BuildScope(RequestContext.Empty).Values);
    }

    [Fact]
    public void An_inheriting_request_takes_the_auth_of_the_nearest_folder()
    {
        var bearer = new AuthConfig { Type = AuthType.Bearer };
        var folder = new FolderModel { Name = "f", Auth = bearer };
        var context = new RequestContext { Folders = [folder] };

        var effective = RequestContextResolver.ResolveAuth(context, AuthConfig.Inherit());

        Assert.Equal("f", effective.InheritedFrom);
        Assert.Same(bearer, effective.Auth);
    }

    [Fact]
    public void Resolving_headers_with_a_given_scope_and_auth_gives_what_resolving_them_itself_gives()
    {
        var folder = new FolderModel { Name = "f", Headers = [new("X-Folder", "{{value}}")] };
        var context = new RequestContext { Folders = [folder], Environment = EnvironmentWith("Env", "value", "v") };
        var request = new HttpRequestModel { Url = "http://x", Headers = [new("X-Own", "1")], Auth = AuthConfig.Inherit() };

        var alone = RequestContextResolver.ResolveHeaders(context, request);
        var given = RequestContextResolver.ResolveHeaders(context, request,
            RequestContextResolver.BuildScope(context), RequestContextResolver.ResolveAuth(context, request.Auth));

        Assert.Equal(alone.HeadersToSend.Select(h => (h.Key, h.Value)), given.HeadersToSend.Select(h => (h.Key, h.Value)));
        Assert.Equal(alone.Inherited.Select(h => (h.Key, h.Value, h.State)), given.Inherited.Select(h => (h.Key, h.Value, h.State)));
        Assert.Equal(alone.AuthHeaderOverride?.Key, given.AuthHeaderOverride?.Key);
        Assert.Contains(given.Inherited, h => h.Key == "X-Folder");
    }
}
