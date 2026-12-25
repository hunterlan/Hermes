using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

/// <summary>
/// The history entries that can't be read, in the storage error dialog. Nothing happens to an entry until the user
/// chooses: fix its line and check again, or delete it. Closing the dialog leaves the rest for the next start.
/// </summary>
public sealed partial class UnreadableHistoryViewModel : ObservableObject
{
    /// <summary>
    /// How many entries are listed at once. After going back to an older Hermes version every entry can be unreadable,
    /// and a dialog with thousands of them would neither open quickly nor help.
    /// </summary>
    public const int MaxShown = 20;

    private readonly WorkspaceService _workspace;
    private readonly DialogService _dialogs;
    private readonly Func<string, Task> _reveal;
    private List<UnreadableEntryViewModel> _entries;

    public UnreadableHistoryViewModel(IEnumerable<StorageError> problems, WorkspaceService workspace, DialogService dialogs,
        Func<string, Task> reveal)
    {
        _workspace = workspace;
        _dialogs = dialogs;
        _reveal = reveal;
        _entries = problems.Select(problem => new UnreadableEntryViewModel(problem, this)).ToList();
        UpdateShown();
    }

    /// <summary>The entries listed: at most <see cref="MaxShown"/>, and others move up as those are settled.</summary>
    public ObservableCollection<UnreadableEntryViewModel> Shown { get; } = [];

    /// <summary>What the choices are, or null when nothing is left to choose.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextStep))]
    public partial string? NextStep { get; private set; }

    /// <summary>How many entries aren't listed, or what deleting all of them did. Null when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string? Note { get; private set; }

    [ObservableProperty]
    public partial string DeleteAllText { get; private set; } = "";

    /// <summary>Only for several entries; a single one has its own button.</summary>
    [ObservableProperty]
    public partial bool CanDeleteAll { get; private set; }

    public bool HasNextStep => NextStep is not null;
    public bool HasNote => Note is not null;

    public Task RevealAsync(UnreadableEntryViewModel entry) => _reveal(entry.File);

    /// <summary>
    /// Reads the entry's file again. That covers every entry of the file, since the user may have fixed several at once.
    /// </summary>
    public async Task CheckAgainAsync(UnreadableEntryViewModel entry)
    {
        if (await TryRefreshAsync(entry.File, entry) && entry.IsPending)
        {
            entry.Outcome = $"Line {entry.Line.Number} still can't be read.";
        }
    }

    public async Task DeleteAsync(UnreadableEntryViewModel entry)
    {
        if (!await TryDeleteAsync([entry.Problem], entry))
        {
            return;
        }

        entry.Settle("The entry was deleted.");
        UpdateShown();
        // The lines after it moved up, and their numbers are what the user looks for in the file.
        await TryRefreshAsync(entry.File, entry);
    }

    [RelayCommand]
    private async Task DeleteAll()
    {
        var pending = Pending();
        if (!await _dialogs.ConfirmAsync("Delete unreadable history?",
                $"{pending.Count} history entries that can't be read will be permanently deleted. The other entries stay.", "Delete all"))
        {
            return;
        }

        if (await TryDeleteAsync(pending.Select(entry => entry.Problem).ToList(), entry: null))
        {
            _entries = _entries.Except(pending).ToList();
            UpdateShown();
            Note = $"{pending.Count} entries were deleted.";
        }
    }

    private async Task<bool> TryDeleteAsync(IReadOnlyList<StorageError> problems, UnreadableEntryViewModel? entry)
    {
        try
        {
            await _workspace.DeleteUnreadableHistoryAsync(problems);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowFailure(StorageErrorDescriber.Describe(exception, problems[0].Location!, "History", StorageOperation.Write), entry);
            return false;
        }
    }

    /// <summary>
    /// Brings the entries of <paramref name="file"/> in line with what it holds now. Entries that aren't a problem any
    /// more leave the list, except <paramref name="actedOn"/>, which stays to show the outcome. False when the file
    /// couldn't be read.
    /// </summary>
    private async Task<bool> TryRefreshAsync(string file, UnreadableEntryViewModel actedOn)
    {
        List<StorageError> problems;
        try
        {
            problems = [.. await _workspace.CheckHistoryFileAsync(file)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowFailure(StorageErrorDescriber.Describe(exception, file, "History"), actedOn);
            return false;
        }

        var ofFile = Pending().Where(entry => entry.File == file).ToList();
        // An unchanged line may have moved, so lines are matched by text first; one edited but still unreadable by number.
        var unmatched = ofFile.Where(entry => !TryMatch(entry, problems, problem => entry.Line.HasText(problem.Line!.Text))).ToList();
        var settled = unmatched.Where(entry => !TryMatch(entry, problems, problem => entry.Line.Number == problem.Line!.Number)).ToList();
        if (settled.Remove(actedOn))
        {
            actedOn.Settle($"Line {actedOn.Line.Number} is no longer a problem. Entries that can be read again are back in History.");
        }

        _entries = [.. _entries.Except(settled), .. problems.Select(problem => new UnreadableEntryViewModel(problem, this))];
        UpdateShown();
        return true;
    }

    private static bool TryMatch(UnreadableEntryViewModel entry, List<StorageError> problems, Predicate<StorageError> isSameLine)
    {
        var index = problems.FindIndex(isSameLine);
        if (index < 0)
        {
            return false;
        }

        entry.Problem = problems[index];
        problems.RemoveAt(index);
        return true;
    }

    private void ShowFailure(StorageError failure, UnreadableEntryViewModel? entry)
    {
        if (entry is null)
        {
            Note = failure.Message;
        }
        else
        {
            entry.Outcome = failure.Message;
        }
    }

    private List<UnreadableEntryViewModel> Pending() => _entries.Where(entry => entry.IsPending).ToList();

    private void UpdateShown()
    {
        var pending = Pending();
        var listed = pending.Take(MaxShown).ToHashSet();
        var shown = _entries.Where(entry => !entry.IsPending || listed.Contains(entry)).ToList();
        if (!shown.SequenceEqual(Shown))
        {
            Shown.Clear();
            foreach (var entry in shown)
            {
                Shown.Add(entry);
            }
        }

        var hidden = pending.Count - listed.Count;
        NextStep = pending.FirstOrDefault()?.NextStep;
        Note = hidden > 0 ? $"And {hidden} more. They are listed as you fix or delete the ones above." : null;
        CanDeleteAll = pending.Count > 1;
        DeleteAllText = $"Delete all {pending.Count} entries";
    }
}
