using Hermes.App.ViewModels;
using Hermes.Core.Models;
using Hermes.Core.Storage;

namespace Hermes.App.Tests;

public class SavedResponsesViewModelTests
{
    private readonly List<SavedResponse> _shown = [];

    private static SavedResponse SavedWith(int statusCode) =>
        new() { Response = new ResponseModel { StatusCode = statusCode, ReasonPhrase = "OK" } };

    /// <summary>A list whose pane shows every response at once and records it in <see cref="_shown"/>.</summary>
    private SavedResponsesViewModel ListShowing(bool shows = true) => new(response =>
    {
        _shown.Add(response);
        return Task.FromResult(shows);
    });

    [Fact]
    public void The_label_counts_the_earlier_responses()
    {
        var saved = ListShowing();
        Assert.Equal("", saved.Label);
        Assert.False(saved.HasItems);

        saved.SetSaved([SavedWith(200)]);
        Assert.Equal("Saved", saved.Label);
        Assert.True(saved.HasItems);

        saved.SetSaved([SavedWith(200), SavedWith(201)]);
        Assert.Equal("Saved · 1 earlier response", saved.Label);

        saved.SetSaved([SavedWith(200), SavedWith(201), SavedWith(202)]);
        Assert.Equal("Saved · 2 earlier responses", saved.Label);
        Assert.Empty(_shown);
    }

    [Fact]
    public async Task Opening_the_list_shows_the_newest_response()
    {
        var saved = ListShowing();
        var newest = SavedWith(200);

        saved.SetSaved([newest, SavedWith(201)]);
        await saved.ShowNewestAsync();

        Assert.Same(newest, Assert.Single(_shown));
        Assert.Null(saved.ViewingEarlier);
    }

    [Fact]
    public async Task Picking_an_earlier_response_shows_it_and_marks_it_as_earlier()
    {
        var saved = ListShowing();
        saved.SetSaved([SavedWith(200), SavedWith(201)]);

        await saved.ShowSavedCommand.ExecuteAsync(saved.Items[1]);

        Assert.Same(saved.Items[1].Saved, Assert.Single(_shown));
        Assert.Same(saved.Items[1], saved.ViewingEarlier);

        await saved.ShowSavedCommand.ExecuteAsync(saved.Items[0]);

        Assert.Null(saved.ViewingEarlier);
    }

    [Fact]
    public async Task An_earlier_response_the_pane_did_not_show_is_not_marked()
    {
        var saved = ListShowing(shows: false);
        saved.SetSaved([SavedWith(200), SavedWith(201)]);

        await saved.ShowSavedCommand.ExecuteAsync(saved.Items[1]);

        Assert.Null(saved.ViewingEarlier);
    }

    [Fact]
    public void A_just_saved_response_goes_first_and_the_list_stays_within_its_limit()
    {
        var saved = ListShowing();
        for (var i = 0; i < WorkspaceRepository.MaxSavedResponses + 2; i++)
        {
            saved.AddSaved(SavedWith(200 + i));
        }

        Assert.Equal(WorkspaceRepository.MaxSavedResponses, saved.Items.Count);
        Assert.Equal(200 + WorkspaceRepository.MaxSavedResponses + 1, saved.Items[0].Saved.Response.StatusCode);
        Assert.True(saved.Items[0].IsLatest);
        Assert.False(saved.Items[1].IsLatest);
    }
}
