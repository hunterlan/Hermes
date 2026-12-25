using System.Net;
using System.Net.Sockets;
using Avalonia.Headless.XUnit;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Auth;
using Hermes.Core.Models.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

public class AuthEditorTests
{
    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    [AvaloniaFact]
    public async Task Without_a_browser_the_sign_in_address_is_shown_to_copy()
    {
        using var oauth = new OAuth2Service();
        string? copied = null;
        var auth = new AuthEditorViewModel(oauth, _ => Task.FromResult(false), text => Task.FromResult(copied = text), new TestAuthEditorContext(), allowInherit: false);
        auth.Load(new AuthConfig
        {
            Type = AuthType.OAuth2,
            OAuth2 =
            {
                GrantType = OAuth2GrantType.AuthorizationCode, AuthUrl = "https://auth.test/authorize", AccessTokenUrl = "https://auth.test/token",
                ClientId = "c", RedirectUri = $"http://localhost:{FreePort()}/callback",
            },
        });

        auth.OAuth.TokenButtonCommand.Execute(null);
        await UiTestHelpers.WaitUntil(() => auth.OAuth.TokenRequest.AuthorizationUrl is not null);
        Assert.StartsWith("https://auth.test/authorize?", auth.OAuth.TokenRequest.AuthorizationUrl);
        await auth.OAuth.TokenRequest.CopyAuthorizationUrlCommand.ExecuteAsync(null);
        Assert.Equal(auth.OAuth.TokenRequest.AuthorizationUrl, copied);

        auth.OAuth.TokenButtonCommand.Execute(null);
        await UiTestHelpers.WaitUntil(() => !auth.OAuth.TokenRequest.IsRunning);
        Assert.Null(auth.OAuth.TokenRequest.AuthorizationUrl);
    }

    [AvaloniaFact]
    public async Task A_collection_has_nothing_above_its_auth_and_uses_the_app_wide_ssl_setting()
    {
        var workspace = App.Services.GetRequiredService<WorkspaceService>();
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var collection = await workspace.CreateCollectionAsync("Auth context " + Guid.NewGuid());
        try
        {
            await vm.TabHost.OpenCollectionAsync(collection);
            var tab = Assert.IsType<CollectionTabViewModel>(vm.Tabs.ActiveTab);
            IAuthEditorContext context = tab;

            Assert.Null(context.ResolveInheritedAuth());
            Assert.Empty(context.ChainSource().OuterLevels);
            Assert.Equal(SslSettingSource.AppWide, context.SslSource);
            Assert.Equal(App.Services.GetRequiredService<SettingsService>().Current.VerifySsl, context.VerifySsl);
        }
        finally
        {
            await workspace.DeleteCollectionAsync(collection);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Token_requests_follow_the_request_SSL_setting()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var tab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);

        IAuthEditorContext context = tab;
        tab.Settings.VerifySslOverride = false;
        Assert.False(context.VerifySsl);
        tab.Settings.VerifySslOverride = true;
        Assert.True(context.VerifySsl);
        window.Close();
    }
}
