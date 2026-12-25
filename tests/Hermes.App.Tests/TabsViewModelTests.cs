using Avalonia.Headless.XUnit;

namespace Hermes.App.Tests;

/// <summary>The list of tabs on its own: order, the active tab, pins and titles.</summary>
public class TabsViewModelTests
{
    [AvaloniaFact]
    public async Task A_new_tab_opens_next_to_the_active_one()
    {
        using var fixture = new TabsFixture();
        var first = await fixture.OpenBlankAsync("A");
        await fixture.OpenBlankAsync("C");
        fixture.Tabs.SelectTabCommand.Execute(first);

        var second = await fixture.OpenBlankAsync("B");

        Assert.Equal("A B C", fixture.Titles);
        Assert.Same(second, fixture.Tabs.ActiveTab);
        Assert.True(second.IsActive);
        Assert.False(first.IsActive);
    }

    [AvaloniaFact]
    public async Task A_tab_whose_place_is_gone_is_added_instead()
    {
        using var fixture = new TabsFixture();
        var closed = await fixture.OpenBlankAsync("Closed");
        await fixture.OpenBlankAsync("Kept");
        var shown = await fixture.OpenBlankAsync("Shown");
        fixture.Tabs.Items.Remove(shown);
        fixture.Tabs.ActiveTab = fixture.Tabs.Items[1];
        fixture.Tabs.RemoveTab(closed);

        fixture.Tabs.Show(shown, replaced: closed);

        Assert.Equal("Kept Shown", fixture.Titles);
        Assert.Same(shown, fixture.Tabs.ActiveTab);
    }

    [AvaloniaFact]
    public async Task Removing_the_active_tab_activates_the_one_that_takes_its_place()
    {
        using var fixture = new TabsFixture();
        await fixture.OpenBlankAsync("A");
        var middle = await fixture.OpenBlankAsync("B");
        var last = await fixture.OpenBlankAsync("C");
        fixture.Tabs.ActiveTab = middle;

        fixture.Tabs.RemoveTab(middle);
        Assert.Same(last, fixture.Tabs.ActiveTab);

        fixture.Tabs.RemoveTab(last);
        Assert.Equal("A", fixture.Tabs.ActiveTab!.Title);

        fixture.Tabs.RemoveTab(fixture.Tabs.ActiveTab);
        Assert.Null(fixture.Tabs.ActiveTab);
        Assert.False(fixture.Tabs.HasTabs);
    }

    [AvaloniaFact]
    public async Task Pinned_tabs_sit_at_the_start_and_unpinning_puts_a_tab_after_them()
    {
        using var fixture = new TabsFixture();
        var first = await fixture.OpenBlankAsync("A");
        await fixture.OpenBlankAsync("B");
        var last = await fixture.OpenBlankAsync("C");

        fixture.Tabs.TogglePinCommand.Execute(last);
        fixture.Tabs.TogglePinCommand.Execute(first);
        Assert.Equal("C A B", fixture.Titles);

        fixture.Tabs.TogglePinCommand.Execute(last);
        Assert.Equal("A C B", fixture.Titles);
    }

    [AvaloniaFact]
    public async Task Next_and_previous_go_around_the_ends()
    {
        using var fixture = new TabsFixture();
        fixture.Tabs.NextTabCommand.Execute(null);
        Assert.Null(fixture.Tabs.ActiveTab);

        var first = await fixture.OpenBlankAsync("A");
        var last = await fixture.OpenBlankAsync("B");

        fixture.Tabs.NextTabCommand.Execute(null);
        Assert.Same(first, fixture.Tabs.ActiveTab);
        fixture.Tabs.PreviousTabCommand.Execute(null);
        Assert.Same(last, fixture.Tabs.ActiveTab);
    }

    [AvaloniaFact]
    public async Task Requests_with_the_same_name_show_their_collection()
    {
        using var fixture = new TabsFixture();
        var shop = await fixture.Temp.Workspace.CreateCollectionAsync("Shop");
        var bank = await fixture.Temp.Workspace.CreateCollectionAsync("Bank");
        await fixture.Host.OpenRequestAsync(await fixture.AddRequestAsync(shop, "Login"));
        var shopTab = fixture.Tabs.ActiveTab!;
        Assert.Null(shopTab.TitlePrefix);

        await fixture.Host.OpenRequestAsync(await fixture.AddRequestAsync(bank, "Login"));
        var bankTab = fixture.Tabs.ActiveTab!;
        Assert.Equal("Shop", shopTab.TitlePrefix);
        Assert.Equal("Bank", bankTab.TitlePrefix);

        fixture.Tabs.RemoveTab(bankTab);
        Assert.Null(shopTab.TitlePrefix);
    }
}
