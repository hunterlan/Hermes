using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Auth;
using Hermes.Core.Models.Auth;

namespace Hermes.App.Tests;

public class AuthEditorChangeTrackingTests
{
    private static AuthEditorViewModel CreateEditor(OAuth2Service oauth)
    {
        var editor = new AuthEditorViewModel(oauth, _ => Task.FromResult(false), _ => Task.CompletedTask, new TestAuthEditorContext(), allowInherit: false);
        editor.Load(new AuthConfig { Type = AuthType.Basic });
        return editor;
    }

    [AvaloniaFact]
    public void Changing_a_credential_or_the_type_counts_as_an_edit()
    {
        using var oauth = new OAuth2Service();
        var editor = CreateEditor(oauth);
        var changes = 0;
        editor.Changed += () => changes++;

        editor.BasicUsername = "alice";
        editor.OAuth.OAuthUsePkce = false;
        editor.SelectedType = editor.Types.Single(type => type.Value == AuthType.Bearer);

        Assert.Equal(3, changes);
    }

    [AvaloniaFact]
    public void Display_and_token_state_changes_do_not_count_as_edits()
    {
        using var oauth = new OAuth2Service();
        var editor = CreateEditor(oauth);
        var changes = 0;
        editor.Changed += () => changes++;

        editor.OAuth.TokenRequest.Failure = new RequestFailureViewModel(OAuth2FailureDescriber.FromMessage("No token."), _ => Task.CompletedTask);
        editor.OAuth.TokenRequest.IsRunning = true;
        editor.OAuth.TokenRequest.Status = "Requesting token…";
        editor.OAuth.TokenRequest.AuthorizationUrl = "https://auth.test/authorize";
        editor.RefreshInherited();

        Assert.Equal(0, changes);
    }
}
