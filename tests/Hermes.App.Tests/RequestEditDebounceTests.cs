using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>The preview and the dirty check read the whole request, so they run once typing pauses.</summary>
public class RequestEditDebounceTests
{
    private static RequestTabViewModel OpenTab(TempWorkspace temp) => new(RequestTabTestServices.Create(temp), new NullTabHost(),
        new HttpRequestModel { Id = Guid.NewGuid(), Name = "Probe", Url = "https://example.com/a" });

    [AvaloniaFact]
    public async Task Typing_updates_the_preview_once_typing_pauses()
    {
        using var temp = new TempWorkspace();
        using var tab = OpenTab(temp);
        var resolvedUrls = new List<string>();
        tab.Preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RequestPreviewViewModel.ResolvedUrl))
            {
                resolvedUrls.Add(tab.Preview.ResolvedUrl);
            }
        };

        tab.UrlEditor.Url = "https://example.com/ab";
        tab.UrlEditor.Url = "https://example.com/abc";
        tab.UrlEditor.Url = "https://example.com/abcd";

        Assert.Equal("https://example.com/a", tab.Preview.ResolvedUrl);
        await UiTestHelpers.WaitUntil(() => resolvedUrls.Count > 0);
        Assert.Equal(["https://example.com/abcd"], resolvedUrls);
    }

    [AvaloniaFact]
    public void The_first_edit_of_a_clean_tab_marks_it_unsaved_at_once()
    {
        using var temp = new TempWorkspace();
        using var tab = OpenTab(temp);

        tab.UrlEditor.Url = "https://example.com/ab";

        Assert.True(tab.IsDirty);
        Assert.True(tab.ToSession().RequestDraft is { Url: "https://example.com/ab" });
    }

    [AvaloniaFact]
    public void Edits_waiting_for_the_pause_can_be_applied_now()
    {
        using var temp = new TempWorkspace();
        using var tab = OpenTab(temp);

        tab.UrlEditor.Url = "https://example.com/ab";
        tab.UrlEditor.Url = "https://example.com/a";
        Assert.True(tab.IsDirty);

        tab.ApplyPendingEdits();

        Assert.False(tab.IsDirty);
        Assert.Equal("https://example.com/a", tab.Preview.ResolvedUrl);
    }
}
