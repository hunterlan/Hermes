using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>Builds the changed copy of the current settings that <c>SettingsService.SaveChangedAsync</c> takes.</summary>
internal static class SettingsCopy
{
    public static AppSettings With(AppSettings current, Action<AppSettings> change)
    {
        var copy = current.Copy();
        change(copy);
        return copy;
    }
}
