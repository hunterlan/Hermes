using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.App.Views.Dialogs;
using Hermes.Core.Import;
using Hermes.Core.Models;
using Hermes.Core.Storage;
using Hermes.TestSupport;

namespace Hermes.App.Tests;

/// <summary>Sending a request whose files came from an import asks first, through the tab's one way of sending.</summary>
public sealed class ImportedFileSendTests : IDisposable
{
    private readonly TempWorkspace _temp = new();
    private readonly Window _window = new() { Width = 800, Height = 600 };
    private readonly LocalHttpServer _server;
    private readonly string _first;
    private readonly string _second;
    private int _requestsReceived;

    public ImportedFileSendTests()
    {
        _window.Show();
        _server = new LocalHttpServer((context, _) =>
        {
            Interlocked.Increment(ref _requestsReceived);
            context.Response.Close();
            return Task.CompletedTask;
        });
        _first = Path.Combine(_temp.Root, "first.txt");
        _second = Path.Combine(_temp.Root, "second.txt");
        File.WriteAllText(_first, "one");
        File.WriteAllText(_second, "two");
    }

    public void Dispose()
    {
        _window.Close();
        _server.Dispose();
        _temp.Dispose();
    }

    private async Task<RequestTabViewModel> OpenImportedAsync()
    {
        // Quoted, as in a shell: unquoted, the backslashes of a Windows path are escapes and disappear.
        var model = CurlParser.Parse($"curl {_server.Url} -F 'a=@{_first}' -F 'b=@{_second}'");
        var collection = await _temp.Workspace.CreateCollectionAsync("Shared");
        await _temp.Workspace.AddNodeAsync(collection, null, model);
        var services = RequestTabTestServices.Create(_temp, new DialogService { Owner = _window });
        return new RequestTabViewModel(services, new NullTabHost(), model);
    }

    private async Task<MessageDialog> NextDialog()
    {
        await UiTestHelpers.WaitUntil(() => _window.OwnedWindows.OfType<MessageDialog>().Any());
        return _window.OwnedWindows.OfType<MessageDialog>().Single();
    }

    private static async Task Finish(Task send)
    {
        await UiTestHelpers.WaitUntil(() => send.IsCompleted);
        await send;
    }

    private HttpRequestModel Reloaded() =>
        (HttpRequestModel)new WorkspaceRepository(_temp.Root).LoadCollections().Single().Items.Single();

    [AvaloniaFact]
    public async Task One_question_names_every_file_and_the_host()
    {
        var tab = await OpenImportedAsync();

        var send = tab.Sending.SendCommand.ExecuteAsync(null);
        var dialog = await NextDialog();

        var text = string.Join('\n', dialog.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text));
        Assert.Contains(_first, text);
        Assert.Contains(_second, text);
        Assert.Contains(new Uri(_server.Url).Authority, text);
        dialog.Close("cancel");
        await Finish(send);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_and_Escape_send_and_record_nothing(bool escape)
    {
        var tab = await OpenImportedAsync();

        var send = tab.Sending.SendCommand.ExecuteAsync(null);
        var dialog = await NextDialog();
        if (escape)
        {
            dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        }
        else
        {
            dialog.Close();
        }

        await Finish(send);

        Assert.Equal(0, _requestsReceived);
        Assert.Empty(_temp.Workspace.History);
        Assert.False(tab.Response.HasResponse);
        Assert.All(Reloaded().Body.FormData, field => Assert.Null(field.ImportedFile!.ConfirmedPath));
    }

    [AvaloniaFact]
    public async Task Send_is_asked_once_and_the_yes_is_saved_without_marking_the_tab_as_edited()
    {
        var tab = await OpenImportedAsync();
        Assert.True(tab.Body.FormData.Rows[0].HasUnconfirmedFile);

        var send = tab.Sending.SendCommand.ExecuteAsync(null);
        (await NextDialog()).Close("confirm");
        await Finish(send);
        await Finish(tab.Sending.SendCommand.ExecuteAsync(null));
        tab.ApplyPendingEdits();

        Assert.Equal(2, _requestsReceived);
        Assert.False(tab.IsDirty);
        Assert.False(tab.Body.FormData.Rows[0].HasUnconfirmedFile);
        await _temp.Workspace.FlushWritesAsync();
        Assert.Equal([_first, _second], Reloaded().Body.FormData.Select(field => field.ImportedFile!.ConfirmedPath));
        Assert.Equal(_first, _temp.Workspace.History[0].Request.Body.FormData[0].ImportedFile!.ConfirmedPath);
    }

    [AvaloniaFact]
    public async Task A_yes_saves_none_of_the_other_unsaved_edits()
    {
        var tab = await OpenImportedAsync();
        tab.Name = "Edited";

        var send = tab.Sending.SendCommand.ExecuteAsync(null);
        (await NextDialog()).Close("confirm");
        await Finish(send);
        await _temp.Workspace.FlushWritesAsync();

        Assert.True(tab.IsDirty);
        Assert.NotEqual("Edited", Reloaded().Name);
        Assert.Equal(_first, Reloaded().Body.FormData[0].ImportedFile!.ConfirmedPath);
    }

    [AvaloniaFact]
    public async Task Picked_files_are_not_asked_about()
    {
        var tab = await OpenImportedAsync();
        // The same paths the import named: picking them still makes them the user's.
        tab.Body.FormData.Rows[0].UsePickedFile(_first);
        Assert.True(tab.Body.UseChosenBodyFile(_second, _second));

        await Finish(tab.Sending.SendCommand.ExecuteAsync(null));
        tab.ApplyPendingEdits();

        Assert.Equal(1, _requestsReceived);
        Assert.Empty(_window.OwnedWindows);
        Assert.True(tab.IsDirty);
    }

    [AvaloniaFact]
    public async Task Bulk_edit_and_the_session_draft_keep_the_mark()
    {
        var tab = await OpenImportedAsync();

        tab.Body.FormData.IsBulkEdit = true;
        tab.Body.FormData.BulkText = $"renamed:{_second}\na:{_first}.other\n";
        tab.Body.FormData.IsBulkEdit = false;
        var rows = tab.Body.FormData.ToModels();
        tab.Name = "Edited";
        tab.ApplyPendingEdits();

        // "renamed" is a new row, but holds an imported value; "a" was typed over and stays imported.
        Assert.All(rows, row => Assert.NotNull(row.ImportedFile));
        Assert.All(tab.ToSession().RequestDraft!.Body.FormData, row => Assert.NotNull(row.ImportedFile));
    }

    [AvaloniaFact]
    public void Bulk_edit_keeps_a_Windows_path_whole()
    {
        const string path = @"C:\Users\me\.ssh\id_rsa";
        var list = new KeyValueListViewModel(allowFiles: true);
        list.Load([new KeyValueItem("key", path) { Kind = KeyValueKind.File, ImportedFile = new ImportedFile() }]);

        list.IsBulkEdit = true;
        list.IsBulkEdit = false;

        var row = Assert.Single(list.ToModels());
        Assert.Equal(path, row.Value);
        Assert.Equal(KeyValueKind.File, row.Kind);
        Assert.NotNull(row.ImportedFile);
    }
}
