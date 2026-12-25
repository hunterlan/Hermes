using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Problems;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

/// <summary>The errors shown by the storage error dialog, and its Details / Copy details.</summary>
/// <param name="errors">The errors to show.</param>
/// <param name="reveal">Shows a file or folder in the file manager.</param>
/// <param name="copy">Puts text on the clipboard.</param>
/// <param name="unreadableHistory">The errors about history entries, which have choices of their own, or null.</param>
public sealed partial class StorageErrorDialogViewModel(
    IReadOnlyList<ProblemReport> errors,
    Func<string, Task> reveal,
    Func<string, Task> copy,
    UnreadableHistoryViewModel? unreadableHistory = null) : ObservableObject
{
    public IReadOnlyList<StorageErrorItemViewModel> Items { get; } =
        errors.Where(error => unreadableHistory is null || error is not StorageError { Line: not null })
            .Select(error => new StorageErrorItemViewModel(error, reveal)).ToList();

    public UnreadableHistoryViewModel? UnreadableHistory { get; } = unreadableHistory;

    /// <summary>The raw text of every error, separated by blank lines.</summary>
    public string DetailsText { get; } = string.Join("\n\n", errors.Select(error => error.Details));

    /// <summary>What Copy details puts on the clipboard: each error's summary sentence, then its raw text.</summary>
    public string CopyText { get; } = string.Join("\n\n", errors.Select(error => $"{error.Summary}\n{error.Details}"));

    [ObservableProperty]
    public partial string CopyDetailsText { get; private set; } = "Copy details";

    [RelayCommand]
    private async Task CopyDetails()
    {
        await copy(CopyText);
        CopyDetailsText = "Copied!";
    }
}
