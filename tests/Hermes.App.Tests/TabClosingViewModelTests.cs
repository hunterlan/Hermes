using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;

namespace Hermes.App.Tests;

/// <summary>Closing tabs that have nothing to save. What happens after a question is tested in <see cref="TabTests"/>.</summary>
public class TabClosingViewModelTests
{
    [AvaloniaFact]
    public async Task Closing_without_a_tab_closes_the_active_one()
    {
        using var fixture = new TabsFixture();
        await fixture.OpenBlankAsync("A");
        await fixture.OpenBlankAsync("B");

        await fixture.Closing.CloseTabCommand.ExecuteAsync(null);

        Assert.Equal("A", fixture.Titles);
    }

    [AvaloniaFact]
    public async Task Pinned_tabs_survive_closing_the_others_and_closing_all()
    {
        using var fixture = new TabsFixture();
        fixture.Tabs.TogglePinCommand.Execute(await fixture.OpenBlankAsync("Pinned"));
        await fixture.OpenBlankAsync("B");
        var kept = await fixture.OpenBlankAsync("C");

        await fixture.Closing.CloseOtherTabsCommand.ExecuteAsync(kept);
        Assert.Equal("Pinned C", fixture.Titles);

        await fixture.Closing.CloseAllTabsCommand.ExecuteAsync(null);
        Assert.Equal("Pinned", fixture.Titles);
    }

    [AvaloniaFact]
    public async Task Only_edits_the_session_cant_keep_are_unsaved_when_quitting()
    {
        using var fixture = new TabsFixture();
        await fixture.OpenBlankAsync("Draft");
        Assert.IsType<RequestTabViewModel>(fixture.Tabs.ActiveTab).UrlEditor.Url = "https://example.com";
        Assert.True(fixture.Tabs.ActiveTab.IsDirty);
        Assert.False(fixture.Closing.HasUnsavedEdits);

        await fixture.Host.OpenCollectionAsync(await fixture.Temp.Workspace.CreateCollectionAsync("Shop"));
        Assert.IsType<CollectionTabViewModel>(fixture.Tabs.ActiveTab).Description = "Edited";

        Assert.True(fixture.Closing.HasUnsavedEdits);
    }
}
