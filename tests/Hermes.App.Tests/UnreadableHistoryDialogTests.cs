using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.App.Views.Dialogs;
using Hermes.Core.Models;
using Hermes.Core.Storage;
using Hermes.TestSupport;

namespace Hermes.App.Tests;

/// <summary>The choice between fixing and deleting a history entry that can't be read, in the dialog at start.</summary>
public sealed class UnreadableHistoryDialogTests : IDisposable
{
    private const string CutShort = "{\"statusCode\": 2";

    private readonly TempWorkspace _temp = new();
    private readonly List<WorkspaceService> _started = [];
    private readonly HistoryEntry _good = new() { StatusCode = 200 };

    private string DayFile { get; }

    public UnreadableHistoryDialogTests()
    {
        _temp.Repository.AppendHistory(_good);
        DayFile = Directory.GetFiles(Path.Combine(_temp.Root, "history")).Single();
    }

    private void AppendRaw(params string[] lines) => File.AppendAllText(DayFile, "\n" + string.Join('\n', lines));

    private void Edit(string line, string replacement) =>
        File.WriteAllText(DayFile, File.ReadAllText(DayFile).Replace(line, replacement));

    /// <summary>The workspace as the next start of Hermes loads it.</summary>
    private WorkspaceService Start()
    {
        var workspace = new WorkspaceService(new WorkspaceRepository(_temp.Root), _temp.Settings, TimeProvider.System);
        _started.Add(workspace);
        return workspace;
    }

    private static StorageErrorDialog Open(WorkspaceService workspace, DialogService? dialogs = null)
    {
        var dialog = new StorageErrorDialog("Some files couldn't be loaded", workspace, dialogs ?? new DialogService());
        dialog.Show();
        UiTestHelpers.Pump();
        return dialog;
    }

    private static UnreadableHistoryViewModel History(StorageErrorDialog dialog) =>
        ((StorageErrorDialogViewModel)dialog.DataContext!).UnreadableHistory!;

    private static string[] ButtonsIn(Window window) => window.GetVisualDescendants().OfType<Button>()
        .Where(button => button.IsEffectivelyVisible).Select(button => button.Content as string).OfType<string>().ToArray();

    private static string?[] TextsIn(Window window) => window.GetVisualDescendants().OfType<TextBlock>()
        .Where(text => text.IsEffectivelyVisible).Select(text => text.Text).ToArray();

    [AvaloniaFact]
    public void An_unreadable_entry_offers_to_fix_or_delete_it()
    {
        AppendRaw(CutShort);

        var dialog = Open(Start());

        Assert.Contains("Reveal file", ButtonsIn(dialog));
        Assert.Contains("Check again", ButtonsIn(dialog));
        Assert.Contains("Delete entry", ButtonsIn(dialog));
        Assert.DoesNotContain(ButtonsIn(dialog), text => text.StartsWith("Delete all"));
        Assert.Contains(TextsIn(dialog), text => text?.Contains("line 3") == true);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Closing_the_dialog_keeps_the_entry_and_asks_again_at_the_next_start()
    {
        AppendRaw(CutShort);
        var before = await File.ReadAllBytesAsync(DayFile, TestContext.Current.CancellationToken);
        var workspace = Start();

        Open(workspace).Close();
        await workspace.FlushHistoryAsync();

        Assert.Equal(before, await File.ReadAllBytesAsync(DayFile, TestContext.Current.CancellationToken));
        Assert.Single(Start().LoadErrors);
    }

    [AvaloniaFact]
    public async Task A_fixed_entry_appears_in_history_without_a_restart()
    {
        AppendRaw(CutShort);
        var workspace = Start();
        var resets = 0;
        workspace.History.CollectionChanged += (_, _) => resets++;
        var dialog = Open(workspace);
        var entry = Assert.Single(History(dialog).Shown);

        await entry.CheckAgainCommand.ExecuteAsync(null);
        Assert.True(entry.IsPending);
        Assert.Equal("Line 3 still can't be read.", entry.Outcome);

        Edit(CutShort, "{\"statusCode\": 201, \"timestamp\": \"2020-01-01T00:00:00Z\"}");
        await entry.CheckAgainCommand.ExecuteAsync(null);
        UiTestHelpers.Pump();

        Assert.Equal([200, 201], workspace.History.Select(item => item.StatusCode));
        Assert.Equal(1, resets);
        Assert.False(entry.IsPending);
        Assert.DoesNotContain("Check again", ButtonsIn(dialog));
        Assert.Contains(entry.Outcome, TextsIn(dialog));
        Assert.False(History(dialog).HasNextStep);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task An_entry_edited_but_still_unreadable_shows_its_new_problem()
    {
        AppendRaw(CutShort);
        var dialog = Open(Start());
        var entry = Assert.Single(History(dialog).Shown);

        Edit(CutShort, "{\"statusCode\": \"two hundred\"}");
        await entry.CheckAgainCommand.ExecuteAsync(null);

        Assert.True(entry.IsPending);
        Assert.Contains("isn't in the form Hermes expects", entry.Summary);
        Assert.Same(entry, Assert.Single(History(dialog).Shown));

        // The line as it is now can be deleted.
        await entry.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(Start().LoadErrors);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Deleting_an_entry_updates_the_line_numbers_of_the_others()
    {
        AppendRaw(CutShort, "{\"second\"");
        var workspace = Start();
        var dialog = Open(workspace);
        var first = History(dialog).Shown[0];
        var second = History(dialog).Shown[1];
        Assert.Equal(4, second.Line.Number);

        await first.DeleteCommand.ExecuteAsync(null);

        Assert.Equal("The entry was deleted.", first.Outcome);
        Assert.Equal(3, second.Line.Number);
        Assert.Contains("line 3", second.Summary);
        Assert.False(History(dialog).CanDeleteAll);
        Assert.Equal(_good.Id, Assert.Single(workspace.History).Id);
        Assert.Contains("{\"second\"", await File.ReadAllLinesAsync(DayFile, TestContext.Current.CancellationToken));
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Many_entries_are_listed_in_part_and_deleted_together_after_a_confirmation()
    {
        const int Hidden = 5;
        AppendRaw(Enumerable.Range(0, UnreadableHistoryViewModel.MaxShown + Hidden).Select(number => $"{{\"cut\": {number}").ToArray());
        var main = new Window();
        main.Show();
        var dialogs = new DialogService { Owner = main };
        var dialog = Open(Start(), dialogs);
        var history = History(dialog);
        Assert.Equal(UnreadableHistoryViewModel.MaxShown, history.Shown.Count);
        Assert.Contains("5 more", history.Note);

        await DeleteAllAnswering("cancel");
        Assert.Equal(UnreadableHistoryViewModel.MaxShown, history.Shown.Count);

        await DeleteAllAnswering("confirm");
        Assert.Empty(history.Shown);
        Assert.Equal("25 entries were deleted.", history.Note);
        var restarted = Start();
        Assert.Empty(restarted.LoadErrors);
        Assert.Equal(_good.Id, Assert.Single(restarted.History).Id);
        dialog.Close();
        main.Close();

        async Task DeleteAllAnswering(string answer)
        {
            var deleting = history.DeleteAllCommand.ExecuteAsync(null);
            await UiTestHelpers.WaitUntil(() => main.OwnedWindows.OfType<MessageDialog>().Any());
            main.OwnedWindows.OfType<MessageDialog>().Single().Close(answer);
            await deleting;
        }
    }

    [AvaloniaFact]
    public async Task A_delete_that_fails_says_so_and_keeps_the_entry()
    {
        AppendRaw(CutShort);
        var dialog = Open(Start());
        var entry = Assert.Single(History(dialog).Shown);
        using (var folder = _temp.Lock("history"))
        {
            Assert.SkipUnless(folder.IsEffective, TempWorkspace.NotEnforced);
            await entry.DeleteCommand.ExecuteAsync(null);
        }

        Assert.True(entry.IsPending);
        Assert.Contains("couldn't be saved", entry.Outcome);
        Assert.Single(Start().LoadErrors);
        dialog.Close();
    }

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void Screenshot_of_the_choice(string theme)
    {
        AppendRaw(CutShort, "{\"statusCode\":201,\"request\":{\"body\":{\"mode\":\"fromTheFuture\"}}}");
        var dialog = Open(Start());
        dialog.RequestedThemeVariant = theme == "Dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        UiTestHelpers.Pump();

        UiTestHelpers.Screenshot(dialog, $"90-unreadable-history-{theme.ToLowerInvariant()}");
        dialog.Close();
    }

    public void Dispose()
    {
        foreach (var workspace in _started)
        {
            workspace.FlushHistoryAsync().Wait(TimeSpan.FromSeconds(10), CancellationToken.None);
            workspace.Dispose();
        }

        _temp.Dispose();
    }
}
