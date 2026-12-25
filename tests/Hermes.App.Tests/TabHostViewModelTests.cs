using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>Opening items in tabs, with tabs on and off, and bringing tabs back from a session.</summary>
public class TabHostViewModelTests
{
    [AvaloniaFact]
    public async Task An_open_item_is_focused_instead_of_opened_again()
    {
        using var fixture = new TabsFixture();
        var collection = await fixture.Temp.Workspace.CreateCollectionAsync("Shop");
        await fixture.Host.OpenCollectionAsync(collection);
        var tab = fixture.Tabs.ActiveTab;
        await fixture.OpenBlankAsync("Other");

        await fixture.Host.OpenContainerAsync(collection.Id);

        Assert.Same(tab, fixture.Tabs.ActiveTab);
        Assert.Equal(2, fixture.Tabs.Items.Count);
    }

    [AvaloniaFact]
    public async Task A_container_that_was_deleted_opens_nothing()
    {
        using var fixture = new TabsFixture();

        await fixture.Host.OpenContainerAsync(Guid.NewGuid());

        Assert.False(fixture.Tabs.HasTabs);
    }

    [AvaloniaFact]
    public async Task A_preview_replaces_the_previous_one_until_it_is_kept()
    {
        using var fixture = new TabsFixture();
        var collection = await fixture.Temp.Workspace.CreateCollectionAsync("Shop");
        var orders = await fixture.AddRequestAsync(collection, "Orders");

        await fixture.Host.PreviewRequestAsync(await fixture.AddRequestAsync(collection, "Login"));
        await fixture.Host.PreviewRequestAsync(orders);
        Assert.Equal("Orders", fixture.Titles);
        Assert.True(fixture.Tabs.ActiveTab!.IsPreview);

        // A full open of the same request keeps the tab.
        await fixture.Host.OpenRequestAsync(orders);
        Assert.False(fixture.Tabs.ActiveTab!.IsPreview);
        await fixture.Host.PreviewRequestAsync(await fixture.AddRequestAsync(collection, "Logout"));
        Assert.Equal("Orders Logout", fixture.Titles);
    }

    [AvaloniaFact]
    public async Task With_tabs_off_an_item_replaces_the_current_tab()
    {
        using var fixture = new TabsFixture(showTabs: false);
        await fixture.OpenBlankAsync("Blank");
        var collection = await fixture.Temp.Workspace.CreateCollectionAsync("Shop");

        await fixture.Host.OpenCollectionAsync(collection);

        Assert.Equal(collection.Id, Assert.Single(fixture.Tabs.Items).EntityId);
    }

    [AvaloniaFact]
    public async Task With_tabs_off_an_untouched_history_draft_is_replaced_but_an_edited_one_asks()
    {
        // Without a window the question can't be shown, so asking throws instead of answering.
        using var fixture = new TabsFixture(showTabs: false);
        await fixture.Host.OpenHistoryDraftAsync(new HttpRequestModel { Name = "First", Url = "https://example.com/1" });
        await fixture.Host.OpenHistoryDraftAsync(new HttpRequestModel { Name = "Second", Url = "https://example.com/2" });
        var second = Assert.IsType<RequestTabViewModel>(Assert.Single(fixture.Tabs.Items));
        Assert.Equal("Second", second.Title);
        Assert.True(second.IsDirty);

        second.UrlEditor.Url = "https://example.com/edited";

        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Host.NewRequestCommand.ExecuteAsync(null));
        Assert.Same(second, Assert.Single(fixture.Tabs.Items));
    }

    [AvaloniaFact]
    public async Task A_session_whose_active_item_was_deleted_activates_the_tab_before_it()
    {
        using var fixture = new TabsFixture();
        var shop = await fixture.Temp.Workspace.CreateCollectionAsync("Shop");
        var bank = await fixture.Temp.Workspace.CreateCollectionAsync("Bank");

        fixture.Host.Restore([TabOf(shop, isPinned: true), TabOf(new CollectionModel()), TabOf(bank)], activeIndex: 1);

        Assert.Equal("Shop Bank", fixture.Titles);
        Assert.Equal(shop.Id, fixture.Tabs.ActiveTab!.EntityId);
        Assert.True(fixture.Tabs.ActiveTab.IsPinned);
    }

    [AvaloniaFact]
    public async Task With_tabs_off_only_the_active_tab_of_a_session_comes_back()
    {
        using var fixture = new TabsFixture(showTabs: false);
        var shop = await fixture.Temp.Workspace.CreateCollectionAsync("Shop");
        var bank = await fixture.Temp.Workspace.CreateCollectionAsync("Bank");

        fixture.Host.Restore([TabOf(shop), TabOf(bank)], activeIndex: 1);

        Assert.Equal("Bank", fixture.Titles);
    }

    [AvaloniaFact]
    public void A_session_without_tabs_that_still_exist_starts_with_a_blank_request()
    {
        using var fixture = new TabsFixture();

        fixture.Host.Restore([TabOf(new CollectionModel())], activeIndex: 0);

        var tab = Assert.IsType<RequestTabViewModel>(Assert.Single(fixture.Tabs.Items));
        Assert.False(tab.IsDirty);
        Assert.Same(tab, fixture.Tabs.ActiveTab);
    }

    private static SessionTab TabOf(CollectionModel collection, bool isPinned = false) =>
        new() { Kind = SessionTabKind.Collection, EntityId = collection.Id, IsPinned = isPinned };
}
