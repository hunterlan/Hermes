using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Hermes.App.ViewModels;
using Hermes.App.Views.Dialogs;
using Hermes.Core.Models;
using Hermes.Core.Storage;

namespace Hermes.App.Tests;

/// <summary>The user goes on editing while a tab is being written: those edits aren't on disk, so they stay unsaved.</summary>
public class EditDuringSaveTests
{
    private static async Task<CollectionTabViewModel> OpenCollectionAsync(TempWorkspace temp)
    {
        var collection = await temp.Workspace.CreateCollectionAsync("Pets");
        var main = TabTestServices.CreateMain(temp);
        await main.TabHost.OpenCollectionAsync(collection);
        return main.Tabs.Items.OfType<CollectionTabViewModel>().Single();
    }

    private static async Task<FolderTabViewModel> OpenFolderAsync(TempWorkspace temp)
    {
        var collection = await temp.Workspace.CreateCollectionAsync("Pets");
        var folder = new FolderModel { Name = "Cats" };
        await temp.Workspace.AddNodeAsync(collection, null, folder);
        var main = TabTestServices.CreateMain(temp);
        await main.TabHost.OpenFolderAsync(folder);
        return main.Tabs.Items.OfType<FolderTabViewModel>().Single();
    }

    private static async Task<EnvironmentModel> AddEnvironmentAsync(TempWorkspace temp)
    {
        var environment = new EnvironmentModel { Name = "Staging", Variables = [new Variable("a", "a1"), new Variable("b", "b1")] };
        Assert.True(await temp.Workspace.AddEnvironmentAsync(environment));
        return environment;
    }

    private static async Task<EnvironmentTabViewModel> OpenEnvironmentAsync(TempWorkspace temp)
    {
        var environment = await AddEnvironmentAsync(temp);
        var main = TabTestServices.CreateMain(temp);
        await main.TabHost.OpenEnvironmentAsync(environment);
        return main.Tabs.Items.OfType<EnvironmentTabViewModel>().Single();
    }

    private static async Task<EnvironmentMatrixTabViewModel> OpenMatrixAsync(TempWorkspace temp)
    {
        await AddEnvironmentAsync(temp);
        var main = TabTestServices.CreateMain(temp);
        await main.TabHost.OpenEnvironmentMatrixAsync();
        return main.Tabs.Items.OfType<EnvironmentMatrixTabViewModel>().Single();
    }

    private static WorkspaceRepository Disk(TempWorkspace temp) => new(temp.Root, null);

    private static CollectionModel CollectionOnDisk(TempWorkspace temp, Guid id) => Disk(temp).LoadCollections().Single(c => c.Id == id);

    private static List<Variable> VariablesOnDisk(TempWorkspace temp) => Disk(temp).LoadEnvironments().Single().Variables;

    private static MatrixCell Cell(EnvironmentMatrixTabViewModel matrix, string name) =>
        matrix.Rows.Single(r => r.Name == name).Cells.Single(c => !c.Column.IsGlobals);

    private static VariableRowViewModel Row(EnvironmentTabViewModel tab, string key) => tab.Variables.Rows.Single(r => r.Key == key);

    private static void SetValue(VariableRowViewModel row, string value) => (row.InitialValue, row.CurrentValue) = (value, value);

    [AvaloniaFact]
    public async Task A_request_edited_during_a_save_stays_unsaved()
    {
        using var held = new HeldWrites();
        var collection = await held.Temp.Workspace.CreateCollectionAsync("Pets");
        var request = new HttpRequestModel { Name = "R", Url = "https://one.example.com" };
        await held.Temp.Workspace.AddNodeAsync(collection, null, request);
        var main = TabTestServices.CreateMain(held.Temp);
        await main.TabHost.OpenRequestAsync(request);
        var tab = main.Tabs.Items.OfType<RequestTabViewModel>().Single(t => t.RequestId == request.Id);
        tab.UrlEditor.Url = "https://two.example.com";

        Assert.True(await held.SaveAsync(tab, () => tab.UrlEditor.Url = "https://three.example.com"));
        tab.ApplyPendingEdits();

        Assert.True(tab.IsDirty);
        Assert.NotNull(tab.ToSession().RequestDraft);
        Assert.Equal("https://two.example.com", ((HttpRequestModel)CollectionOnDisk(held.Temp, collection.Id).Items.Single()).Url);

        Assert.True(await tab.SaveAsync());
        Assert.False(tab.IsDirty);
    }

    [AvaloniaFact]
    public async Task A_collection_edited_during_a_save_stays_unsaved()
    {
        using var held = new HeldWrites();
        var tab = await OpenCollectionAsync(held.Temp);
        (tab.Name, tab.Description) = ("Animals", "first");

        Assert.True(await held.SaveAsync(tab, () => (tab.Name, tab.Description) = ("Beasts", "second")));

        Assert.True(tab.IsDirty);
        Assert.Equal(("Beasts", "second"), (tab.Name, tab.Description));
        var saved = CollectionOnDisk(held.Temp, tab.EntityId);
        Assert.Equal(("Animals", "first"), (saved.Name, saved.Description));

        Assert.True(await tab.SaveAsync());
        Assert.False(tab.IsDirty);
        Assert.Equal("Beasts", CollectionOnDisk(held.Temp, tab.EntityId).Name);
    }

    [AvaloniaFact]
    public async Task A_folder_edited_during_a_save_stays_unsaved()
    {
        using var held = new HeldWrites();
        var tab = await OpenFolderAsync(held.Temp);
        (tab.Name, tab.Description) = ("Dogs", "first");

        Assert.True(await held.SaveAsync(tab, () => (tab.Name, tab.Description) = ("Birds", "second")));

        Assert.True(tab.IsDirty);
        Assert.Equal(("Birds", "second"), (tab.Name, tab.Description));

        Assert.True(await tab.SaveAsync());
        Assert.False(tab.IsDirty);
    }

    [AvaloniaFact]
    public async Task An_environment_edited_during_a_save_stays_unsaved()
    {
        using var held = new HeldWrites();
        var tab = await OpenEnvironmentAsync(held.Temp);
        SetValue(Row(tab, "a"), "a2");

        Assert.True(await held.SaveAsync(tab, () =>
        {
            tab.Name = "Production";
            SetValue(Row(tab, "a"), "a3");
            SetValue(Row(tab, "b"), "b2");
        }));

        Assert.True(tab.IsDirty);
        Assert.Equal(("Production", "a3", "b2"), (tab.Name, Row(tab, "a").CurrentValue, Row(tab, "b").CurrentValue));
        Assert.Equal(["a2", "b1"], VariablesOnDisk(held.Temp).Select(v => v.EffectiveValue));

        Assert.True(await tab.SaveAsync());
        Assert.False(tab.IsDirty);
        Assert.Equal(["a3", "b2"], VariablesOnDisk(held.Temp).Select(v => v.EffectiveValue));
    }

    [AvaloniaFact]
    public async Task A_variable_deleted_during_a_save_is_deleted_by_the_next_save()
    {
        using var held = new HeldWrites();
        var tab = await OpenEnvironmentAsync(held.Temp);
        SetValue(Row(tab, "a"), "a2");

        Assert.True(await held.SaveAsync(tab, () => Row(tab, "b").RemoveCommand.Execute(null)));
        Assert.True(tab.IsDirty);
        Assert.True(await tab.SaveAsync());

        Assert.False(tab.IsDirty);
        Assert.Equal(["a"], VariablesOnDisk(held.Temp).Select(v => v.Key));
    }

    [AvaloniaFact]
    public async Task A_matrix_edited_during_a_save_stays_unsaved()
    {
        using var held = new HeldWrites();
        var matrix = await OpenMatrixAsync(held.Temp);
        Cell(matrix, "a").Value = "a2";

        Assert.True(await held.SaveAsync(matrix, () =>
        {
            Cell(matrix, "a").Value = "a3";
            Cell(matrix, "b").Value = "b2";
        }));

        Assert.True(matrix.IsDirty);
        Assert.Equal(("a3", "b2"), (Cell(matrix, "a").Value, Cell(matrix, "b").Value));

        Assert.True(await matrix.SaveAsync());
        Assert.False(matrix.IsDirty);
        Assert.Equal(["a3", "b2"], VariablesOnDisk(held.Temp).Select(v => v.EffectiveValue));
    }

    [AvaloniaFact]
    public async Task A_matrix_variable_renamed_or_added_during_a_save_stays_unsaved()
    {
        using var held = new HeldWrites();
        var matrix = await OpenMatrixAsync(held.Temp);
        matrix.Rows.Single(r => r.Name == "a").Name = " renamed ";

        Assert.True(await held.SaveAsync(matrix, () =>
        {
            matrix.Rows.Single(r => r.Name == "b").Name = "later";
            matrix.AddVariableCommand.Execute(null);
            matrix.Rows[^1].Name = "added";
            Cell(matrix, "added").Value = "new";
        }));

        Assert.True(matrix.IsDirty);
        Assert.Equal(["added", "later", "renamed"], matrix.Rows.Select(r => r.Name).Order());
        Assert.Equal(["renamed", "b"], VariablesOnDisk(held.Temp).Select(v => v.Key));

        Assert.True(await matrix.SaveAsync());
        Assert.False(matrix.IsDirty);
        Assert.Equal(["renamed", "later", "added"], VariablesOnDisk(held.Temp).Select(v => v.Key));
    }

    [AvaloniaFact]
    public async Task Closing_a_tab_asks_again_when_it_was_edited_while_saving()
    {
        using var held = new HeldWrites();
        var collection = await held.Temp.Workspace.CreateCollectionAsync("Pets");
        var window = new Window { Width = 800, Height = 600 };
        var main = TabTestServices.CreateMain(held.Temp, window);
        await main.TabHost.OpenCollectionAsync(collection);
        var tab = main.Tabs.Items.OfType<CollectionTabViewModel>().Single();
        tab.Description = "first";

        held.Hold();
        var close = main.TabClosing.CloseTab(tab);
        var first = await WaitForPrompt(window, null);
        first.Close("save");
        await UiTestHelpers.WaitUntil(() => collection.Description == "first");
        tab.Description = "second";
        held.Release();
        var second = await WaitForPrompt(window, first);
        second.Close("cancel");
        await UiTestHelpers.WaitUntil(() => close.IsCompleted);

        Assert.Contains(tab, main.Tabs.Items);
        Assert.True(tab.IsDirty);
        Assert.Equal("second", tab.Description);
        window.Close();
    }

    private static async Task<MessageDialog> WaitForPrompt(Window owner, MessageDialog? previous)
    {
        MessageDialog? prompt = null;
        await UiTestHelpers.WaitUntil(() => (prompt = owner.OwnedWindows.OfType<MessageDialog>().SingleOrDefault(d => d != previous)) is not null);
        return prompt!;
    }

    [AvaloniaTheory]
    [InlineData(" Animals ", "Animals")]
    [InlineData("  ", "New Collection")]
    public async Task A_save_without_edits_meanwhile_leaves_the_tab_clean(string typed, string saved)
    {
        using var held = new HeldWrites();
        var tab = await OpenCollectionAsync(held.Temp);
        tab.Name = typed;

        Assert.True(await held.SaveAsync(tab, () => { }));

        Assert.False(tab.IsDirty);
        Assert.Equal((saved, saved), (tab.Name, CollectionOnDisk(held.Temp, tab.EntityId).Name));
    }

    [AvaloniaFact]
    public async Task An_edit_undone_during_a_save_is_unsaved_since_the_file_has_it()
    {
        using var held = new HeldWrites();
        var tab = await OpenCollectionAsync(held.Temp);
        tab.Description = "first";

        Assert.True(await held.SaveAsync(tab, () => tab.Description = ""));

        Assert.True(tab.IsDirty);
        Assert.Equal("first", CollectionOnDisk(held.Temp, tab.EntityId).Description);
    }
}
