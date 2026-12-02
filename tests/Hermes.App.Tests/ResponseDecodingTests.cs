using Avalonia.Headless.XUnit;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>A response's body is decoded off the UI thread; the pane shows the loading state until it is done.</summary>
public class ResponseDecodingTests
{
    private static ResponseModel Json(int statusCode, string body) => new()
    {
        StatusCode = statusCode,
        ReasonPhrase = "OK",
        ContentType = "application/json",
        Body = System.Text.Encoding.UTF8.GetBytes(body),
    };

    [AvaloniaFact]
    public void The_pane_shows_loading_until_the_body_is_decoded()
    {
        using var temp = new TempWorkspace();
        using var response = new ResponseViewModel(new DialogService(), temp.Settings);

        var showing = response.SetResponseAsync(Json(200, "{\"a\":1}"));

        Assert.True(response.IsLoading);
        Assert.False(response.HasResponse);
        Assert.Equal("", response.PrettyText);

        UiTestHelpers.WaitFor(showing);

        Assert.False(response.IsLoading);
        Assert.True(response.HasResponse);
        Assert.Equal("200 OK", response.StatusText);
        Assert.Contains("\"a\": 1", response.PrettyText);
        Assert.Equal("json", response.Language);
    }

    [AvaloniaFact]
    public void Only_the_latest_response_is_shown_when_two_are_decoded_at_once()
    {
        using var temp = new TempWorkspace();
        using var response = new ResponseViewModel(new DialogService(), temp.Settings);

        var first = response.SetResponseAsync(Json(200, "{\"first\":true}"));
        var second = response.SetResponseAsync(Json(201, "{\"second\":true}"));
        UiTestHelpers.WaitFor(Task.WhenAll(first, second));

        Assert.Equal("201 OK", response.StatusText);
        Assert.Contains("second", response.RawText);
    }

    [AvaloniaFact]
    public void A_failure_while_the_body_is_decoded_stays_on_screen()
    {
        using var temp = new TempWorkspace();
        using var response = new ResponseViewModel(new DialogService(), temp.Settings);

        var showing = response.SetResponseAsync(Json(200, "{}"));
        response.SetFailure(RequestFailure.FromMessage("Connection refused."));
        UiTestHelpers.WaitFor(showing);

        Assert.NotNull(response.Failure);
        Assert.False(response.HasResponse);
        Assert.False(response.IsLoading);
    }

    [AvaloniaFact]
    public void A_saved_response_without_its_body_says_so()
    {
        using var temp = new TempWorkspace();
        using var response = new ResponseViewModel(new DialogService(), temp.Settings);

        response.Saved.SetSavedAndShowNewest([new SavedResponse { Response = Json(200, ""), BodyOmitted = true }]);

        Assert.StartsWith("[Body not saved", response.DisplayText);
        Assert.StartsWith("[Body not saved", response.RawText);
    }
}
