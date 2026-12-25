using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Models;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

/// <summary>The responses saved with a request, and which of them is on screen. The response pane shows the one picked.</summary>
public sealed partial class SavedResponsesViewModel(SavedResponseShower show) : ObservableObject
{
    public ObservableCollection<SavedResponseItem> Items { get; } = [];

    /// <summary>Set while an earlier saved response (not the latest) is on screen.</summary>
    [ObservableProperty] public partial SavedResponseItem? ViewingEarlier { get; set; }

    public bool HasItems => Items.Count > 0;
    public string Label => Items.Count switch
    {
        0 => "",
        1 => "Saved",
        var n => $"Saved · {n - 1} earlier {(n == 2 ? "response" : "responses")}",
    };

    /// <summary>Replaces the saved list. Nothing is shown; see <see cref="ShowNewestAsync"/>.</summary>
    public void SetSaved(IReadOnlyList<SavedResponse> saved)
    {
        Items.Clear();
        for (var i = 0; i < saved.Count; i++)
        {
            Items.Add(new SavedResponseItem(saved[i], i == 0));
        }

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(Label));
        ViewingEarlier = null;
    }

    /// <summary>Shows the newest saved response, if there is one (e.g. when a tab opens).</summary>
    public Task ShowNewestAsync() => Items.Count > 0 ? show(Items[0].Saved) : Task.CompletedTask;

    /// <summary>Puts a just-saved response in front of the list, keeping as many as the workspace stores.</summary>
    public void AddSaved(SavedResponse saved) =>
        SetSaved([saved, .. Items.Select(i => i.Saved).Take(WorkspaceRepository.MaxSavedResponses - 1)]);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ShowSaved(SavedResponseItem item)
    {
        // The pane clears the tag as it starts showing a response, so it is set once this one is on screen.
        if (await show(item.Saved))
        {
            ViewingEarlier = item.IsLatest ? null : item;
        }
    }
}
