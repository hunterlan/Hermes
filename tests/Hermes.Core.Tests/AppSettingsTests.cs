using System.Text.Json;
using Hermes.Core.Models;
using Hermes.Core.Serialization;

namespace Hermes.Core.Tests;

public class AppSettingsTests
{
    [Fact]
    public void A_copy_has_the_same_values_and_changing_it_leaves_the_original_alone()
    {
        var original = new AppSettings
        {
            Theme = ThemePreference.Light,
            Layout = ResponseLayout.Horizontal,
            RequestTimeoutMs = 1500,
            VerifySsl = false,
            FollowRedirects = false,
            MaxResponseSizeMb = 12,
            MaxPrettyResponseSizeMb = 9,
            DataDirectory = "/data/hermes",
            HistoryRetentionDays = 7,
            ShowTabs = false,
            TabViewPoolSize = 5,
            SaveResponses = false,
        };

        var copy = original.Copy();
        copy.DataDirectory = null;
        copy.ShowTabs = true;

        Assert.NotSame(original, copy);
        Assert.Equal("/data/hermes", original.DataDirectory);
        Assert.False(original.ShowTabs);
        Assert.Equal(original.Theme, copy.Theme);
        Assert.Equal(original.Layout, copy.Layout);
        Assert.Equal(original.RequestTimeoutMs, copy.RequestTimeoutMs);
        Assert.Equal(original.VerifySsl, copy.VerifySsl);
        Assert.Equal(original.FollowRedirects, copy.FollowRedirects);
        Assert.Equal(original.MaxResponseSizeMb, copy.MaxResponseSizeMb);
        Assert.Equal(original.MaxPrettyResponseSizeMb, copy.MaxPrettyResponseSizeMb);
        Assert.Equal(original.HistoryRetentionDays, copy.HistoryRetentionDays);
        Assert.Equal(original.TabViewPoolSize, copy.TabViewPoolSize);
        Assert.False(copy.SaveResponses);
    }

    [Fact]
    public void Every_setting_is_a_value_or_a_string_so_a_shallow_copy_is_a_full_copy()
    {
        var reference = typeof(AppSettings).GetProperties()
            .Where(property => !property.PropertyType.IsValueType && property.PropertyType != typeof(string))
            .Select(property => property.Name);

        Assert.Empty(reference);
    }

    [Fact]
    public void Files_from_before_the_save_switches_still_save_responses()
    {
        var settings = JsonSerializer.Deserialize("{}", HermesJsonContext.Default.AppSettings)!;
        var request = JsonSerializer.Deserialize("{\"settings\":{}}", HermesJsonContext.Default.HttpRequestModel)!;

        Assert.True(settings.SaveResponses);
        Assert.False(request.Settings.DontSaveResponses);
    }

    [Fact]
    public void The_request_switch_is_written_only_when_on_and_is_copied()
    {
        var request = new HttpRequestModel();
        Assert.DoesNotContain("dontSaveResponses", ModelCloner.Serialize(request));

        request.Settings.DontSaveResponses = true;

        Assert.True(ModelCloner.Clone(request).Settings.DontSaveResponses);
        Assert.True(((HttpRequestModel)ModelCloner.Duplicate(request)).Settings.DontSaveResponses);
    }
}
