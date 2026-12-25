using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>What is written to the session and what comes back from it, without a window.</summary>
public class SessionViewModelTests
{
    [AvaloniaFact]
    public async Task Saving_writes_the_tabs_the_environment_and_the_sidebar_width()
    {
        using var fixture = new TabsFixture();
        var environment = await fixture.Temp.Workspace.CreateEnvironmentAsync("Staging");
        fixture.Temp.Workspace.ActiveEnvironment = environment;
        await fixture.Host.OpenEnvironmentAsync(environment);
        await fixture.Host.OpenEnvironmentMatrixAsync();
        fixture.Tabs.ActiveTab = fixture.Tabs.Items[0];
        fixture.Session.SidebarWidth = 420;

        await fixture.Session.SaveAsync();

        var saved = fixture.Temp.Workspace.LoadSession();
        Assert.Equal([SessionTabKind.Environment, SessionTabKind.EnvironmentMatrix], saved.Tabs.Select(tab => tab.Kind));
        Assert.Equal(0, saved.ActiveTabIndex);
        Assert.Equal(environment.Id, saved.ActiveEnvironmentId);
        Assert.Equal(420, saved.SidebarWidth);
    }

    [AvaloniaFact]
    public async Task Restoring_brings_back_the_tabs_the_environment_and_the_sidebar_width()
    {
        using var fixture = new TabsFixture();
        var environment = await fixture.Temp.Workspace.CreateEnvironmentAsync("Staging");
        await fixture.Temp.Workspace.SaveSessionAsync(new SessionState
        {
            Tabs = [new SessionTab { Kind = SessionTabKind.Environment, EntityId = environment.Id }, new SessionTab { Kind = SessionTabKind.EnvironmentMatrix }],
            ActiveTabIndex = 1,
            ActiveEnvironmentId = environment.Id,
            SidebarWidth = 420,
        });

        fixture.Session.Restore();

        Assert.Equal(2, fixture.Tabs.Items.Count);
        Assert.IsType<EnvironmentMatrixTabViewModel>(fixture.Tabs.ActiveTab);
        Assert.Same(environment, fixture.Temp.Workspace.ActiveEnvironment);
        Assert.Equal(420, fixture.Session.SidebarWidth);
    }

    [AvaloniaFact]
    public void Without_a_saved_session_a_blank_request_opens()
    {
        using var fixture = new TabsFixture();

        fixture.Session.Restore();

        Assert.IsType<RequestTabViewModel>(Assert.Single(fixture.Tabs.Items));
        Assert.Null(fixture.Temp.Workspace.ActiveEnvironment);
        Assert.Equal(new SessionState().SidebarWidth, fixture.Session.SidebarWidth);
    }

    [AvaloniaTheory]
    [InlineData(20, 200)]
    [InlineData(5000, 600)]
    public async Task A_sidebar_width_out_of_range_is_corrected(double saved, double restored)
    {
        using var fixture = new TabsFixture();
        await fixture.Temp.Workspace.SaveSessionAsync(new SessionState { SidebarWidth = saved });

        fixture.Session.Restore();

        Assert.Equal(restored, fixture.Session.SidebarWidth);
    }

    [AvaloniaFact]
    public async Task Globals_and_a_deleted_environment_are_not_selected()
    {
        using var fixture = new TabsFixture();
        foreach (var id in new[] { fixture.Temp.Workspace.Globals.Id, Guid.NewGuid() })
        {
            await fixture.Temp.Workspace.SaveSessionAsync(new SessionState { ActiveEnvironmentId = id });

            fixture.Session.Restore();

            Assert.Null(fixture.Temp.Workspace.ActiveEnvironment);
        }
    }

    [AvaloniaFact]
    public async Task Only_a_draft_that_cannot_be_kept_stops_the_quit()
    {
        using var fixture = new TabsFixture();
        await fixture.OpenBlankAsync("draft");
        using var locked = fixture.Temp.Lock();
        Assert.SkipUnless(locked.IsEffective, TempWorkspace.NotEnforced);

        Assert.Null(fixture.Session.SaveBeforeQuit());

        ((RequestTabViewModel)fixture.Tabs.ActiveTab!).UrlEditor.Url = "https://example.com/draft";
        Assert.NotNull(fixture.Session.SaveBeforeQuit());
    }
}
