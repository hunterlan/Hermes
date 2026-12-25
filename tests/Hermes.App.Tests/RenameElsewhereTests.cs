using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>A collection, folder or environment is renamed in the sidebar while its tab is open.</summary>
public class RenameElsewhereTests
{
    public enum TabType
    {
        Collection,
        Folder,
        Environment,
    }

    private sealed record OpenTab(EntityTabViewModel Tab, Func<string> SavedName, Func<string, Task> RenameInSidebarAsync, Action Edit, Func<bool> HasEdit);

    private static async Task<OpenTab> OpenAsync(TempWorkspace temp, TabType type)
    {
        var main = TabTestServices.CreateMain(temp);
        if (type == TabType.Environment)
        {
            var environment = await temp.Workspace.CreateEnvironmentAsync("Pets");
            await main.TabHost.OpenEnvironmentAsync(environment);
            var environmentTab = main.Tabs.Items.OfType<EnvironmentTabViewModel>().Single();
            return new OpenTab(environmentTab, () => environment.Name,
                name => main.Environments.CommitRenameAsync(main.Environments.Items.Single(i => i.Model == environment), name),
                () => environmentTab.Color = EnvironmentColor.Red, () => environmentTab.Color == EnvironmentColor.Red);
        }

        var collection = await temp.Workspace.CreateCollectionAsync(type == TabType.Collection ? "Pets" : "Parent");
        IRequestContainer container = collection;
        if (type == TabType.Folder)
        {
            var folder = new FolderModel { Name = "Pets" };
            await temp.Workspace.AddNodeAsync(collection, null, folder);
            await main.TabHost.OpenFolderAsync(folder);
            container = folder;
        }
        else
        {
            await main.TabHost.OpenCollectionAsync(collection);
        }

        var tab = main.Tabs.Items.OfType<ContainerTabViewModel>().Single();
        return new OpenTab(tab, () => container.Name, name => main.Collections.CommitRenameAsync(main.Collections.Find(tab.EntityId)!, name),
            () => tab.Description = "edited", () => tab.Description == "edited");
    }

    [AvaloniaTheory]
    [InlineData(TabType.Collection)]
    [InlineData(TabType.Folder)]
    [InlineData(TabType.Environment)]
    public async Task The_new_name_reaches_a_tab_with_other_unsaved_edits(TabType type)
    {
        using var temp = new TempWorkspace();
        var open = await OpenAsync(temp, type);
        open.Edit();

        await open.RenameInSidebarAsync("Animals");

        Assert.Equal(("Animals", "Animals"), (open.Tab.Name, open.Tab.Title));
        Assert.True(open.HasEdit());
        Assert.True(open.Tab.IsDirty);

        Assert.True(await open.Tab.SaveAsync());
        Assert.Equal("Animals", open.SavedName());
        Assert.False(open.Tab.IsDirty);
    }

    [AvaloniaTheory]
    [InlineData(TabType.Collection)]
    [InlineData(TabType.Folder)]
    [InlineData(TabType.Environment)]
    public async Task A_clean_tab_follows_the_rename_and_stays_clean(TabType type)
    {
        using var temp = new TempWorkspace();
        var open = await OpenAsync(temp, type);

        await open.RenameInSidebarAsync("Animals");

        Assert.Equal("Animals", open.Tab.Name);
        Assert.False(open.Tab.IsDirty);
    }

    [AvaloniaTheory]
    [InlineData(TabType.Collection)]
    [InlineData(TabType.Folder)]
    [InlineData(TabType.Environment)]
    public async Task A_name_typed_in_the_tab_stays_and_wins_when_it_is_saved(TabType type)
    {
        using var temp = new TempWorkspace();
        var open = await OpenAsync(temp, type);
        open.Tab.Name = "Typed";

        await open.RenameInSidebarAsync("Animals");

        Assert.Equal("Typed", open.Tab.Name);
        Assert.True(open.Tab.IsDirty);
        Assert.True(await open.Tab.SaveAsync());
        Assert.Equal("Typed", open.SavedName());
    }
}
