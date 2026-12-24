using Avalonia.Headless.XUnit;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Http;
using Hermes.Core.Storage;

namespace Hermes.App.Tests;

public class MaxResponseSizeSettingsTests
{
    private static SettingsDialogViewModel CreateDialog(TempWorkspace temp, HttpClientProvider http) =>
        new(temp.Settings, new DialogService(), http, AppPaths.DefaultDataDirectory, () => Task.FromResult(true));

    [AvaloniaTheory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("2.5")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1001")]
    public void An_invalid_size_is_explained_and_blocks_save(string text)
    {
        using var temp = new TempWorkspace();
        using var http = new HttpClientProvider();
        var dialog = CreateDialog(temp, http);

        dialog.MaxResponseSizeText = text;

        Assert.Equal("Enter a whole number from 1 to 1000.", dialog.MaxResponseSizeError);
        Assert.False(dialog.SaveCommand.CanExecute(null));
    }

    [AvaloniaTheory]
    [InlineData("1", 1)]
    [InlineData(" 250 ", 250)]
    [InlineData("1000", 1000)]
    public async Task A_valid_size_is_saved(string text, int expected)
    {
        using var temp = new TempWorkspace();
        using var http = new HttpClientProvider();
        var original = temp.Settings.Current;
        var dialog = CreateDialog(temp, http);

        dialog.MaxResponseSizeText = text;

        Assert.Null(dialog.MaxResponseSizeError);
        await dialog.SaveCommand.ExecuteAsync(null);
        Assert.Equal(expected, temp.Settings.Current.MaxResponseSizeMb);
        // The settings file is shared by every test; put it back.
        await temp.Settings.UpdateAsync(original);
    }
}
