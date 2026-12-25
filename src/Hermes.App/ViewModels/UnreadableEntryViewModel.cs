using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

/// <summary>A history entry that can't be read, in the storage error dialog: the user fixes its line or deletes it.</summary>
public sealed partial class UnreadableEntryViewModel(StorageError problem, UnreadableHistoryViewModel owner) : ObservableObject
{
    /// <summary>The problem as last read. Its line number changes when lines before it are removed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    public partial StorageError Problem { get; set; } = problem;

    /// <summary>False once the line is fixed or deleted: nothing is left to choose.</summary>
    [ObservableProperty]
    public partial bool IsPending { get; private set; } = true;

    /// <summary>What the last action did, or null before the first one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOutcome))]
    public partial string? Outcome { get; set; }

    public string Summary => Problem.Summary;

    /// <summary>The choices. The same for every entry, so the dialog shows it once, above them.</summary>
    public string? NextStep => Problem.NextStep;

    public string File => Problem.Location!;
    public UnreadableLine Line => Problem.Line!;
    public bool HasOutcome => Outcome is not null;

    /// <summary>Ends the choice, saying how.</summary>
    public void Settle(string outcome)
    {
        Outcome = outcome;
        IsPending = false;
    }

    [RelayCommand]
    private Task Reveal() => owner.RevealAsync(this);

    [RelayCommand]
    private Task CheckAgain() => owner.CheckAgainAsync(this);

    [RelayCommand]
    private Task Delete() => owner.DeleteAsync(this);
}
