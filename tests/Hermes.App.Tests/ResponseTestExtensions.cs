using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>Puts a response on screen and waits for it, so a test can check the pane right after.</summary>
internal static class ResponseTestExtensions
{
    /// <summary>Shows <paramref name="model"/> and pumps the UI thread until its body is decoded and on screen.</summary>
    public static void ShowNow(this ResponseViewModel response, ResponseModel model, EnvironmentModel? sentWith = null) =>
        UiTestHelpers.WaitFor(response.SetResponseAsync(model, sentWith));

    /// <summary>Replaces the saved list and shows its newest response, waiting until it is on screen.</summary>
    public static void SetSavedAndShowNewest(this SavedResponsesViewModel saved, IReadOnlyList<SavedResponse> responses)
    {
        saved.SetSaved(responses);
        UiTestHelpers.WaitFor(saved.ShowNewestAsync());
    }
}
