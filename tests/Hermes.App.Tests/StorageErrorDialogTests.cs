using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hermes.App.ViewModels;
using Hermes.App.Views.Dialogs;
using Hermes.Core;
using Hermes.Core.Problems;
using Hermes.Core.Storage;

namespace Hermes.App.Tests;

public class StorageErrorDialogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());

    private static Button ButtonNamed(Window window, string text) =>
        window.GetVisualDescendants().OfType<Button>().Single(button => button.IsVisible && Equals(button.Content, text));

    private static void Click(Button button)
    {
        // A click handler runs on the event; a bound command runs only through Button's own click logic.
        if (button.Command is { } command)
        {
            command.Execute(button.CommandParameter);
        }
        else
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        UiTestHelpers.Pump();
    }

    [AvaloniaFact]
    public async Task A_dialog_opened_while_another_is_open_is_owned_by_that_other_one()
    {
        var main = new Window();
        main.Show();
        var service = new Services.DialogService { Owner = main };
        var first = new StorageErrorDialog("First", [], []);
        var second = new StorageErrorDialog("Second", [], []);

        var firstShown = service.ShowDialogAsync<StorageDialogResult>(first);
        var secondShown = service.ShowDialogAsync<StorageDialogResult>(second);
        UiTestHelpers.Pump();

        Assert.Same(main, first.Owner);
        Assert.Same(first, second.Owner);

        second.Close();
        first.Close();
        await secondShown;
        await firstShown;
        var third = new StorageErrorDialog("Third", [], []);
        var thirdShown = service.ShowDialogAsync<StorageDialogResult>(third);
        UiTestHelpers.Pump();
        Assert.Same(main, third.Owner);
        third.Close();
        await thirdShown;
        main.Close();
    }

    [AvaloniaFact]
    public async Task A_dialog_closed_out_of_order_does_not_become_the_owner_of_the_next_one()
    {
        var main = new Window();
        main.Show();
        var service = new Services.DialogService { Owner = main };
        var first = new StorageErrorDialog("First", [], []);
        var second = new StorageErrorDialog("Second", [], []);
        var firstShown = service.ShowDialogAsync<StorageDialogResult>(first);
        var secondShown = service.ShowDialogAsync<StorageDialogResult>(second);
        UiTestHelpers.Pump();

        // Closing a dialog closes the ones stacked on it, so both finish here, the lower one first.
        first.Close();
        await firstShown;
        await secondShown;
        var third = new StorageErrorDialog("Third", [], []);
        var thirdShown = service.ShowDialogAsync<StorageDialogResult>(third);
        UiTestHelpers.Pump();
        Assert.Same(main, third.Owner);

        third.Close();
        await thirdShown;
        var fourth = new StorageErrorDialog("Fourth", [], []);
        var fourthShown = service.ShowDialogAsync<StorageDialogResult>(fourth);
        UiTestHelpers.Pump();

        Assert.Same(main, fourth.Owner);
        fourth.Close();
        await fourthShown;
        main.Close();
    }

    [AvaloniaFact]
    public void The_dialog_shows_the_sentence_and_next_step_and_keeps_the_raw_text_for_details()
    {
        var error = StorageErrorDescriber.Describe(new IOException("No space left on device", unchecked((int)0x80070070)),
            Path.Combine(_dir, "a.json"), "Collection \"Pets\"", StorageOperation.Write);
        var dialog = new StorageErrorDialog("Storage problem", [error], []);
        dialog.Show();
        UiTestHelpers.Pump();

        var texts = dialog.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToList();
        Assert.Contains(error.Summary, texts);
        Assert.Contains("Free up disk space, then try again.", texts);
        Assert.DoesNotContain(texts, text => text?.Contains("No space left") == true);
        Assert.Contains("No space left on device", ((StorageErrorDialogViewModel)dialog.DataContext!).DetailsText);
        dialog.Close();
    }

    [AvaloniaFact]
    public void Details_are_a_collapsed_section()
    {
        var dialog = new StorageErrorDialog("Storage problem", [StorageError.Plain("Something happened.")], []);
        dialog.Show();
        UiTestHelpers.Pump();

        var section = dialog.GetVisualDescendants().OfType<Hermes.App.Controls.CollapsibleSection>().Single();
        Assert.Equal("Details", section.Header);
        Assert.False(section.IsExpanded);
        dialog.Close();
    }

    [Fact]
    public void The_default_folder_is_offered_only_when_another_folder_failed()
    {
        var other = StartupFolderChoices.For(Path.Combine(Path.GetTempPath(), "somewhere-else"), HostPlatform.Linux);
        Assert.Equal([StartupFolderChoices.UseDefaultFolder, StartupFolderChoices.ChooseFolder], other.Select(choice => choice.Id));

        var sameFolder = StartupFolderChoices.For(AppPaths.DefaultDataDirectory + Path.DirectorySeparatorChar, HostPlatform.Linux);
        Assert.Equal([StartupFolderChoices.ChooseFolder], sameFolder.Select(choice => choice.Id));
        Assert.True(sameFolder.Single().PicksFolder);
    }

    [AvaloniaFact]
    public void Move_aside_renames_the_corrupt_file_and_hides_the_button()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "bad.json");
        File.WriteAllText(file, "{ \"name\": \"Pets\", ");
        var error = StorageErrorDescriber.Describe(new System.Text.Json.JsonException(), file, "Collection \"Pets\"",
            file: JsonFileStore.StateOf(file));
        var dialog = new StorageErrorDialog("Some files couldn't be loaded", [error], []);
        dialog.Show();
        UiTestHelpers.Pump();

        Click(ButtonNamed(dialog, "Move aside"));

        Assert.False(File.Exists(file));
        Assert.True(File.Exists(file + ".corrupt"));
        Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<Button>(),
            button => button.IsVisible && Equals(button.Content, "Move aside"));
        dialog.Close();
    }

    [AvaloniaFact]
    public void Moving_a_file_aside_removes_its_next_step_and_reveal_then_names_the_folder()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "bad.json");
        File.WriteAllText(file, "{ \"name\": \"Pets\", ");
        var error = StorageErrorDescriber.Describe(new System.Text.Json.JsonException(), file, "Collection \"Pets\"",
            file: JsonFileStore.StateOf(file));
        var dialog = new StorageErrorDialog("Some files couldn't be loaded", [error], []);
        dialog.Show();
        UiTestHelpers.Pump();
        Assert.Contains(error.NextStep!, VisibleTexts(dialog));
        Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.IsVisible && Equals(button.Content, "Reveal file"));

        Click(ButtonNamed(dialog, "Move aside"));

        Assert.DoesNotContain(error.NextStep!, VisibleTexts(dialog));
        Assert.Contains(VisibleTexts(dialog), text => text?.StartsWith("Moved aside to bad.json.corrupt") == true);
        ButtonNamed(dialog, "Reveal folder");
        dialog.Close();
    }

    [AvaloniaFact]
    public void Reveal_names_a_folder_a_folder_and_a_file_a_file()
    {
        Directory.CreateDirectory(_dir);
        var file = Path.Combine(_dir, "a.json");
        File.WriteAllText(file, "{}");
        var folderError = StorageError.Plain("The folder can't be used.", location: _dir);
        var fileError = StorageError.Plain("The file can't be read.", location: file);
        var dialog = new StorageErrorDialog("Storage problem", [folderError, fileError], []);
        dialog.Show();
        UiTestHelpers.Pump();

        var labels = dialog.GetVisualDescendants().OfType<Button>().Where(button => button.IsVisible)
            .Select(button => button.Content as string).ToList();
        Assert.Contains("Reveal folder", labels);
        Assert.Contains("Reveal file", labels);
        dialog.Close();
    }

    [AvaloniaFact]
    public async Task Copy_details_starts_with_the_summary_sentence()
    {
        var error = StorageErrorDescriber.Describe(new IOException("No space left on device", unchecked((int)0x80070070)),
            Path.Combine(_dir, "a.json"), "Collection \"Pets\"", StorageOperation.Write);
        string? copied = null;
        var viewModel = new StorageErrorDialogViewModel([error], _ => Task.CompletedTask, text =>
        {
            copied = text;
            return Task.CompletedTask;
        });

        await viewModel.CopyDetailsCommand.ExecuteAsync(null);

        Assert.StartsWith(error.Summary + "\n", copied);
        Assert.Contains("No space left on device", copied);
    }

    [AvaloniaFact]
    public void Quit_sits_apart_from_the_choices_and_the_other_actions()
    {
        var dialog = new StorageErrorDialog("Hermes can't start", [StorageError.Plain("The folder can't be used.")],
            StartupFolderChoices.For(Path.Combine(Path.GetTempPath(), "somewhere-else"), HostPlatform.Linux), closeText: "Quit");
        dialog.Show();
        UiTestHelpers.Pump();

        var buttons = dialog.GetVisualDescendants().OfType<Button>().Where(button => button.IsVisible).ToList();
        var left = buttons.Min(button => LeftEdge(dialog, button));
        var quit = ButtonNamed(dialog, "Quit");
        Assert.Equal(left, LeftEdge(dialog, quit));
        foreach (var label in new[] { "Copy details", "Use default folder", "Choose another folder" })
        {
            Assert.True(LeftEdge(dialog, ButtonNamed(dialog, label)) > LeftEdge(dialog, quit) + quit.Bounds.Width);
        }

        Assert.True(LeftEdge(dialog, ButtonNamed(dialog, "Copy details"))
            < LeftEdge(dialog, ButtonNamed(dialog, "Use default folder")));
        dialog.Close();
    }

    [AvaloniaFact]
    public void Quit_is_the_footers_own_close_button_and_closes_the_dialog_without_a_result()
    {
        var dialog = new StorageErrorDialog("Hermes can't start", [StorageError.Plain("The folder can't be used.")],
            [new StorageDialogChoice("Use default folder", "default-folder")], closeText: "Quit");
        var closed = false;
        dialog.Closed += (_, _) => closed = true;
        dialog.Show();
        UiTestHelpers.Pump();

        var quit = ButtonNamed(dialog, "Quit");
        Assert.Equal("PART_LeadingCloseButton", quit.Name);
        Assert.True(quit.IsCancel);
        Click(quit);
        UiTestHelpers.Pump();

        Assert.True(closed);
        Assert.Null(dialog.Result);
    }

    [AvaloniaFact]
    public void A_plain_notice_keeps_its_close_button_at_the_right_of_copy_details()
    {
        var dialog = new StorageErrorDialog("Storage problem", [StorageError.Plain("Something happened.")], []);
        dialog.Show();
        UiTestHelpers.Pump();

        Assert.True(LeftEdge(dialog, ButtonNamed(dialog, "Close"))
            > LeftEdge(dialog, ButtonNamed(dialog, "Copy details")));
        dialog.Close();
    }

    private static double LeftEdge(Window window, Control control) =>
        control.TranslatePoint(new Point(0, 0), window)!.Value.X;

    private static List<string?> VisibleTexts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsVisible).Select(text => text.Text).ToList();

    [AvaloniaFact]
    public void A_choice_closes_the_dialog_with_its_id()
    {
        var error = StorageError.Plain("Data folder can't be used.");
        var dialog = new StorageErrorDialog("Hermes can't start", [error],
            [new StorageDialogChoice("Use default folder", "default-folder")], closeText: "Quit");
        dialog.Show();
        UiTestHelpers.Pump();

        Click(ButtonNamed(dialog, "Use default folder"));

        Assert.Equal("default-folder", dialog.Result?.ChoiceId);
    }

    [AvaloniaFact]
    public void A_problem_that_is_not_a_storage_error_offers_reveal_but_never_move_aside()
    {
        var problem = new ProblemReport("The id file is damaged.", "Repair it.", "raw text", Path.Combine(_dir, "workspace.json"));
        var dialog = new StorageErrorDialog("Storage problem", [problem], []);
        dialog.Show();
        UiTestHelpers.Pump();

        var visibleButtons = dialog.GetVisualDescendants().OfType<Button>()
            .Where(button => button.IsVisible).Select(button => button.Content as string).ToList();
        Assert.Contains("Reveal folder", visibleButtons);
        Assert.DoesNotContain("Move aside", visibleButtons);
        Assert.Equal("raw text", ((StorageErrorDialogViewModel)dialog.DataContext!).DetailsText);
        dialog.Close();
    }

    [AvaloniaFact]
    public void An_error_without_a_location_offers_no_file_actions()
    {
        var dialog = new StorageErrorDialog("Storage problem", [StorageError.Plain("Something happened.")], []);
        dialog.Show();
        UiTestHelpers.Pump();

        var visibleButtons = dialog.GetVisualDescendants().OfType<Button>()
            .Where(button => button.IsVisible).Select(button => button.Content as string).ToList();
        Assert.DoesNotContain("Reveal file", visibleButtons);
        Assert.DoesNotContain("Move aside", visibleButtons);
        Assert.Contains("Copy details", visibleButtons);
        dialog.Close();
    }

    [AvaloniaFact]
    [UnsupportedOSPlatform("windows")]
    public void An_unusable_data_subfolder_shows_the_startup_dialog_naming_it_with_the_three_choices()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Folder permissions are set with Unix modes here.");
        var collections = Path.Combine(_dir, "collections");
        Directory.CreateDirectory(collections);
        File.SetUnixFileMode(collections, UnixFileMode.None);
        try
        {
            var error = DataFolderCheck.FindUnusableSubfolder(_dir);
            Assert.SkipWhen(error is null, "Running with rights that ignore folder permissions (root).");

            var dialog = new StorageErrorDialog("Hermes can't start", [error!], StartupFolderChoices.For(_dir, HostPlatform.Linux), closeText: "Quit");
            dialog.Show();
            UiTestHelpers.Pump();

            var texts = dialog.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ToList();
            Assert.Contains(texts, text => text?.Contains($"Collections folder \"{collections}\"") == true);
            Assert.Contains(texts, text => text?.Contains("your collections stay in this one") == true);
            var visibleButtons = dialog.GetVisualDescendants().OfType<Button>()
                .Where(button => button.IsVisible).Select(button => button.Content as string).ToList();
            Assert.Contains("Use default folder", visibleButtons);
            Assert.Contains("Choose another folder", visibleButtons);
            Assert.Contains("Quit", visibleButtons);
            dialog.Close();
        }
        finally
        {
            File.SetUnixFileMode(collections, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }
}
