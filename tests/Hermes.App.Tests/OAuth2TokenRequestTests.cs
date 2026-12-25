using System.Text;
using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Auth;
using Hermes.Core.Models.Auth;
using Hermes.TestSupport;

namespace Hermes.App.Tests;

/// <summary>Getting a token: how each outcome is shown, and what the editor does with a token it receives.</summary>
public class OAuth2TokenRequestTests
{
    private const string TokenAnswer = """{"access_token":"new-token","refresh_token":"new-refresh","expires_in":3600}""";

    private static LocalHttpServer TokenServer() => new(async (context, cancellationToken) =>
    {
        context.Response.ContentType = "application/json";
        await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(TokenAnswer), cancellationToken);
        context.Response.Close();
    });

    private static OAuth2TokenRequestViewModel CreateRequest(OAuth2Service oauth) =>
        new(oauth, _ => Task.FromResult(true), _ => Task.CompletedTask, new TestAuthEditorContext());

    private static OAuth2Auth ClientCredentials(string tokenUrl) =>
        new() { GrantType = OAuth2GrantType.ClientCredentials, AccessTokenUrl = tokenUrl, ClientId = "client" };

    [AvaloniaFact]
    public async Task A_received_token_is_returned()
    {
        using var server = TokenServer();
        using var oauth = new OAuth2Service();
        using var request = CreateRequest(oauth);

        var token = await request.RunAsync(ClientCredentials(server.Url));

        Assert.Equal("new-token", token?.AccessToken);
        Assert.Equal("Token received.", request.Status);
        Assert.Null(request.Failure);
        Assert.False(request.IsRunning);
    }

    [AvaloniaFact]
    public async Task A_failure_is_kept_until_it_is_cleared()
    {
        using var oauth = new OAuth2Service();
        using var request = CreateRequest(oauth);

        var token = await request.RunAsync(ClientCredentials($"http://127.0.0.1:{ClosedPort.Find()}/token"));

        Assert.Null(token);
        Assert.Equal("", request.Status);
        Assert.NotNull(request.Failure);
        Assert.Equal("Try again", request.FailureActionLabel);
        Assert.False(request.IsRunning);

        request.Clear();

        Assert.Null(request.Failure);
        Assert.Equal("", request.FailureActionLabel);
    }

    [AvaloniaFact]
    public async Task Cancelling_ends_the_request_without_a_failure()
    {
        using var server = new LocalHttpServer((_, cancellationToken) => Task.Delay(Timeout.Infinite, cancellationToken));
        using var oauth = new OAuth2Service();
        using var request = CreateRequest(oauth);

        var running = request.RunAsync(ClientCredentials(server.Url));
        Assert.True(request.IsRunning);
        Assert.Equal("Requesting token…", request.Status);
        request.CancelCommand.Execute(null);

        Assert.Null(await running);
        Assert.Equal("Cancelled.", request.Status);
        Assert.Null(request.Failure);
        Assert.False(request.IsRunning);
    }

    [AvaloniaFact]
    public async Task The_editor_keeps_a_received_token_as_an_edit()
    {
        using var server = TokenServer();
        using var oauth = new OAuth2Service();
        using var editor = new AuthEditorViewModel(oauth, _ => Task.FromResult(true), _ => Task.CompletedTask, new TestAuthEditorContext(),
            allowInherit: false);
        editor.Load(new AuthConfig { Type = AuthType.OAuth2, OAuth2 = ClientCredentials(server.Url) });
        var changes = 0;
        editor.Changed += () => changes++;

        await editor.OAuth.GetNewAccessTokenCommand.ExecuteAsync(null);

        var saved = editor.ToModel().OAuth2;
        Assert.Equal("new-token", saved.AccessToken);
        Assert.Equal("new-refresh", saved.RefreshToken);
        Assert.NotNull(saved.ExpiresAt);
        Assert.StartsWith("Expires ", editor.OAuth.TokenExpiry);
        Assert.True(changes > 0);
    }
}
