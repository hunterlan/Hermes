using Avalonia.Headless.XUnit;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

/// <summary>The two ways to keep responses out of the data folder; what they do to a send is in <see cref="RequestSendViewModelTests"/>.</summary>
public class SaveResponsesSwitchTests : IAsyncDisposable
{
    // Resolved inside the test, once the headless app is running.
    private SettingsService _settings = null!;
    private bool _originalSaveResponses;

    [AvaloniaFact]
    public async Task The_settings_dialog_saves_the_app_setting()
    {
        _settings = App.Services.GetRequiredService<SettingsService>();
        _originalSaveResponses = _settings.Current.SaveResponses;
        var dialog = new SettingsDialogViewModel(_settings, new DialogService(), App.Services.GetRequiredService<HttpClientProvider>(),
            Path.GetTempPath(), () => Task.FromResult(true));
        Assert.Equal(_originalSaveResponses, dialog.SaveResponses);

        dialog.SaveResponses = !_originalSaveResponses;
        await dialog.SaveCommand.ExecuteAsync(null);

        Assert.Equal(!_originalSaveResponses, _settings.Current.SaveResponses);
    }

    [AvaloniaFact]
    public async Task The_request_switch_marks_the_tab_unsaved_stays_in_the_session_and_survives_a_pasted_curl_command()
    {
        using var temp = new TempWorkspace();
        using var tab = new RequestTabViewModel(RequestTabTestServices.Create(temp), new NullTabHost(), new HttpRequestModel { Name = "Login" });
        Assert.False(tab.IsDirty);

        tab.Settings.DontSaveResponses = true;
        tab.UrlEditor.Url = "curl https://example.test/login";
        await UiTestHelpers.WaitUntil(() => tab.UrlEditor.Url == "https://example.test/login");

        Assert.True(tab.IsDirty);
        Assert.True(tab.ToSession().RequestDraft!.Settings.DontSaveResponses);
    }

    // Settings are shared, so the test puts them back, waiting until that is written.
    public async ValueTask DisposeAsync()
    {
        if (_settings is not null)
        {
            await _settings.SaveChangedAsync(SettingsCopy.With(_settings.Current, s => s.SaveResponses = _originalSaveResponses));
        }
    }
}
