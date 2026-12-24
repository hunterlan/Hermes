using Avalonia.Headless.XUnit;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>A response that was cut off at the size limit says so wherever its size or its file is offered.</summary>
public class TruncatedResponseTests
{
    private static ResponseModel Truncated(long? fullSize) => new()
    {
        StatusCode = 200,
        ReasonPhrase = "OK",
        ContentType = "application/json",
        HeadersSize = 100,
        Body = new byte[2048],
        IsBodyTruncated = true,
        FullBodySize = fullSize,
    };

    private static ResponseViewModel Showing(TempWorkspace temp, ResponseModel model)
    {
        var response = new ResponseViewModel(new DialogService(), temp.Settings);
        response.ShowNow(model);
        return response;
    }

    [AvaloniaFact]
    public void The_full_size_is_shown_when_it_is_known()
    {
        using var temp = new TempWorkspace();
        using var response = Showing(temp, Truncated(fullSize: 4096));

        Assert.True(response.IsTruncated);
        Assert.Equal("2 KB of 4 KB", response.SizeText);
        Assert.Contains("Full size: 4 KB", response.TruncationDetails);
    }

    [AvaloniaFact]
    public void Without_a_full_size_the_part_that_was_read_is_named()
    {
        using var temp = new TempWorkspace();
        using var response = Showing(temp, Truncated(fullSize: null));

        Assert.True(response.IsTruncated);
        Assert.Equal("first 2 KB", response.SizeText);
        Assert.DoesNotContain("Full size", response.TruncationDetails);
    }

    [AvaloniaFact]
    public void A_complete_response_after_a_truncated_one_is_not_marked()
    {
        using var temp = new TempWorkspace();
        using var response = Showing(temp, Truncated(fullSize: 4096));

        response.ShowNow(new ResponseModel { StatusCode = 200, Body = new byte[2048] });

        Assert.False(response.IsTruncated);
        Assert.Equal("2 KB", response.SizeText);
    }

    [Fact]
    public void The_suggested_file_name_says_the_body_is_not_complete()
    {
        Assert.Equal("response-truncated.json", ResponseViewModel.SuggestedFileName(Truncated(fullSize: null)));
        Assert.Equal("response.json", ResponseViewModel.SuggestedFileName(new ResponseModel { ContentType = "application/json" }));
    }
}
