using Avalonia.Controls;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Auth;
using Hermes.Core.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

/// <summary>Creates the main window's view model over a test workspace, for tests that open several tabs.</summary>
internal static class TabTestServices
{
    public static MainWindowViewModel CreateMain(TempWorkspace temp, Window? owner = null)
    {
        var window = owner ?? new Window { Width = 800, Height = 600 };
        window.Show();
        var dialogs = new DialogService { Owner = window };
        var sender = new RequestSendService(temp.Workspace, App.Services.GetRequiredService<IRequestExecutor>());
        return new MainWindowViewModel(new TabServices(temp.Workspace, sender, new RequestSaveService(temp.Workspace, dialogs),
            App.Services.GetRequiredService<OAuth2Service>(), dialogs, temp.Settings,
            App.Services.GetRequiredService<HttpClientProvider>(), App.Services.GetRequiredService<ManualService>(), TimeProvider.System));
    }
}
