using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.Core.Headers;
using Hermes.Core.Http;
using Hermes.Core.Models;
using Hermes.Core.Storage;
using Hermes.Core.Web;

namespace Hermes.App.ViewModels;

public sealed partial class ResponseViewModel : ObservableObject, IDisposable
{
    private readonly DialogService _dialogs;
    private readonly SettingsService _settings;
    private ResponseModel? _response;

    // Goes up each time the pane is asked to show something: a response, a failure, loading or nothing. A body
    // decoded for an older generation than the current one is dropped.
    private int _displayGeneration;
    private bool _isDisposed;

    public ResponseViewModel(DialogService dialogs, SettingsService settings)
    {
        _dialogs = dialogs;
        _settings = settings;
        Pane = new ResponsePaneLayoutViewModel(settings);
        Sent = new SentRequestViewModel(dialogs);
        Saved = new SavedResponsesViewModel(ShowSavedResponseAsync);
    }

    /// <summary>How the pane is laid out: stacked or side by side, collapsed, and its split.</summary>
    public ResponsePaneLayoutViewModel Pane { get; }

    /// <summary>The request that went out, for the "Sent request" tab.</summary>
    public SentRequestViewModel Sent { get; }

    /// <summary>The responses saved with the request.</summary>
    public SavedResponsesViewModel Saved { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(ShowsTruncated))]
    public partial bool HasResponse { get; set; }

    /// <summary>Why there is no response; null while there is one, or none was asked for yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial RequestFailureViewModel? Failure { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPretty))]
    [NotifyPropertyChangedFor(nameof(IsRaw))]
    [NotifyPropertyChangedFor(nameof(IsPreview))]
    [NotifyPropertyChangedFor(nameof(IsTextView))]
    [NotifyPropertyChangedFor(nameof(DisplayText))]
    [NotifyPropertyChangedFor(nameof(DisplayLanguage))]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    public partial ResponseViewMode ViewMode { get; set; } = ResponseViewMode.Pretty;

    [ObservableProperty] public partial string StatusText { get; set; } = "";

    /// <summary>The status code alone, for the collapsed strip, which has no room for the reason.</summary>
    [ObservableProperty] public partial string StatusCodeText { get; set; } = "";
    [ObservableProperty] public partial string TimeText { get; set; } = "";
    [ObservableProperty] public partial string SizeText { get; set; } = "";
    [ObservableProperty] public partial string TimingDetails { get; set; } = "";
    [ObservableProperty] public partial string SizeDetails { get; set; } = "";

    /// <summary>True when only the start of the body was read, because it is larger than the max response size.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTruncated))]
    public partial bool IsTruncated { get; set; }

    /// <summary>Whether the header has the "Truncated" tag: like the status, time and size, only while there is a response.</summary>
    public bool ShowsTruncated => HasResponse && IsTruncated;
    [ObservableProperty] public partial string TruncationDetails { get; set; } = "";
    [ObservableProperty] public partial bool IsSuccess { get; set; }
    [ObservableProperty] public partial bool IsRedirect { get; set; }
    [ObservableProperty] public partial bool IsClientOrServerError { get; set; }
    [ObservableProperty] public partial bool IsClientError { get; set; }
    [ObservableProperty] public partial bool IsServerError { get; set; }

    /// <summary>The environment the shown response was sent with, as it was at the time; null when unknown or none.</summary>
    [ObservableProperty] public partial string? SentWithEnvironmentName { get; set; }
    [ObservableProperty] public partial EnvironmentColor SentWithEnvironmentColor { get; set; }

    // Timing bar: time to first byte vs download.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WaitText))]
    [NotifyPropertyChangedFor(nameof(DownloadText))]
    public partial double WaitMs { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WaitText))]
    [NotifyPropertyChangedFor(nameof(DownloadText))]
    public partial double DownloadMs { get; set; }
    public string WaitText => $"Wait {WaitMs:0} ms";
    public string DownloadText => $"Download {DownloadMs:0} ms";

    [ObservableProperty] public partial string PrettyText { get; set; } = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    public partial string RawText { get; set; } = "";
    [ObservableProperty] public partial string Language { get; set; } = "text";
    [ObservableProperty] public partial bool IsTooLargeForPretty { get; set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreviewImage))]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    public partial Bitmap? PreviewImage { get; set; }

    public List<KeyValueItem> Headers { get; private set; } = [];
    public List<ResponseCookie> Cookies { get; private set; } = [];
    public string HeadersBadge => Headers.Count > 0 ? $" ({Headers.Count})" : "";
    public string CookiesBadge => Cookies.Count > 0 ? $" ({Cookies.Count})" : "";

    public bool IsEmpty => !HasResponse && !IsLoading && Failure is null;

    // ---- the failure on screen ----

    /// <summary>Raised when the person picks a next step on the failure. The request tab handles it, since it owns the request.</summary>
    public event EventHandler<RequestFailureActionEventArgs>? FailureActionRequested;

    public bool IsPretty => ViewMode == ResponseViewMode.Pretty;
    public bool IsRaw => ViewMode == ResponseViewMode.Raw;
    public bool IsPreview => ViewMode == ResponseViewMode.Preview;
    public bool IsTextView => ViewMode != ResponseViewMode.Preview;
    public bool HasPreviewImage => PreviewImage is not null;

    /// <summary>Text shown in the body editor for the current view mode.</summary>
    public string DisplayText => ViewMode == ResponseViewMode.Pretty && !IsTooLargeForPretty ? PrettyText : RawText;

    /// <summary>
    /// Text for the Preview pane when there is no image. Empty in the other modes, so a tab switch doesn't load a large
    /// body into the preview editor that nobody is looking at.
    /// </summary>
    public string PreviewText => IsPreview && !HasPreviewImage ? RawText : "";

    /// <summary>Syntax highlighting for the current view mode; Raw is plain text like in Postman.</summary>
    public string DisplayLanguage => ViewMode == ResponseViewMode.Pretty && !IsTooLargeForPretty ? Language : "text";

    [RelayCommand]
    private void SetViewMode(ResponseViewMode mode) => ViewMode = mode;

    public void BeginLoading()
    {
        _displayGeneration++;
        IsLoading = true;
        Failure = null;
    }

    public void SetCancelled()
    {
        IsLoading = false;
    }

    public void SetFailure(RequestFailure failure)
    {
        _displayGeneration++;
        IsLoading = false;
        HasResponse = false;
        _response = null;
        Saved.ViewingEarlier = null;
        Failure = new RequestFailureViewModel(failure, _dialogs.CopyTextAsync);
        // A result is never hidden: the pane opens to show why there is none.
        Pane.Expand();
    }

    /// <summary>
    /// Shows <paramref name="response"/>. The body is decoded and prettified off the UI thread; until that finishes
    /// the pane shows the loading state over what it showed before. Completes once the response is on screen.
    /// </summary>
    /// <param name="sentWith">The environment the request was resolved with; null for none or a saved response, which doesn't record it.</param>
    public Task SetResponseAsync(ResponseModel response, EnvironmentModel? sentWith = null) =>
        ShowAsync(response, sentWith, bodyNotice: null);

    private async Task<bool> ShowSavedResponseAsync(SavedResponse saved)
    {
        var bodyNotice = saved.BodyOmitted ? "[Body not saved: larger than 2 MB. Send again to see it.]" : null;
        if (!await ShowAsync(saved.Response, sentWith: null, bodyNotice))
        {
            return false;
        }

        Sent.SetSavedRequest(saved.SentRequest);
        return true;
    }

    /// <summary>True once the response is on screen; false when the pane was asked to show something else meanwhile.</summary>
    private async Task<bool> ShowAsync(ResponseModel response, EnvironmentModel? sentWith, string? bodyNotice)
    {
        var generation = ++_displayGeneration;
        IsLoading = true;
        Failure = null;
        // Showing a saved earlier response sets the tag again after this, in SavedResponsesViewModel.ShowSaved.
        Saved.ViewingEarlier = null;

        var maxPrettyBytes = _settings.Current.MaxPrettyResponseSizeMb * ByteSizeText.BytesPerMegabyte;
        var body = await Task.Run(() => ResponseContentDecoder.DecodeForDisplay(response, maxPrettyBytes, bodyNotice));
        if (generation != _displayGeneration || _isDisposed)
        {
            body.PreviewImage?.Dispose();
            return false;
        }
        Apply(response, sentWith, body);
        return true;
    }

    private void Apply(ResponseModel response, EnvironmentModel? sentWith, DecodedResponseBody body)
    {
        _response = response;
        IsLoading = false;
        SentWithEnvironmentName = sentWith?.Name;
        SentWithEnvironmentColor = sentWith?.Color ?? EnvironmentColor.None;

        StatusText = $"{response.StatusCode} {response.ReasonPhrase}";
        StatusCodeText = response.StatusCode.ToString();
        IsSuccess = response.StatusCode is >= 200 and < 300;
        IsRedirect = response.StatusCode is >= 300 and < 400;
        IsClientOrServerError = response.StatusCode >= 400;
        IsClientError = response.StatusCode is >= 400 and < 500;
        IsServerError = response.StatusCode >= 500;
        WaitMs = response.TimeToFirstByte.TotalMilliseconds;
        DownloadMs = Math.Max(0, (response.TotalTime - response.TimeToFirstByte).TotalMilliseconds);
        TimeText = FormatDuration(response.TotalTime);
        TimingDetails = $"Time to first byte: {FormatDuration(response.TimeToFirstByte)}\nDownload: {FormatDuration(response.TotalTime - response.TimeToFirstByte)}\nTotal: {FormatDuration(response.TotalTime)}";
        SizeText = DescribeSize(response);
        IsTruncated = response.IsBodyTruncated;
        TruncationDetails = DescribeTruncation(response);
        SizeDetails = $"Headers: {ByteSizeText.Format(response.HeadersSize)}\nBody: {DescribeBodySize(response)}\n{response.HttpVersion}";

        Sent.SetWithheldHeaders(response.WithheldHeaders);
        Headers = response.Headers.ToList();
        Cookies = response.Cookies.ToList();
        OnPropertyChanged(nameof(Headers));
        OnPropertyChanged(nameof(Cookies));
        OnPropertyChanged(nameof(HeadersBadge));
        OnPropertyChanged(nameof(CookiesBadge));

        var oldPreview = PreviewImage;
        PreviewImage = body.PreviewImage;
        oldPreview?.Dispose();

        IsTooLargeForPretty = body.IsTooLargeForPretty;
        RawText = body.RawText;
        Language = body.Language;
        PrettyText = body.PrettyText;

        if (body.IsImage)
        {
            ViewMode = ResponseViewMode.Preview;
        }
        else if (ViewMode == ResponseViewMode.Preview)
        {
            ViewMode = ResponseViewMode.Pretty;
        }

        HasResponse = true;
        OnPropertyChanged(nameof(DisplayText));
        OnPropertyChanged(nameof(DisplayLanguage));
        // A result is never hidden: the pane opens when one arrives.
        Pane.Expand();
    }

    public void Clear()
    {
        _displayGeneration++;
        _response = null;
        HasResponse = false;
        IsLoading = false;
        Failure = null;
        Saved.ViewingEarlier = null;
        PrettyText = RawText = "";
        var oldPreview = PreviewImage;
        PreviewImage = null;
        oldPreview?.Dispose();
        OnPropertyChanged(nameof(DisplayText));
    }

    /// <summary>Releases the preview image; the view model is not used afterwards.</summary>
    public void Dispose()
    {
        _isDisposed = true;
        Pane.Dispose();
        var oldPreview = PreviewImage;
        PreviewImage = null;
        oldPreview?.Dispose();
    }

    [RelayCommand]
    private void RunFailureAction(RequestFailureAction action)
    {
        if (Failure is { } failure)
        {
            FailureActionRequested?.Invoke(this, new RequestFailureActionEventArgs(action, failure.Model));
        }
    }

    [RelayCommand]
    private async Task Copy()
    {
        if (HasResponse)
        {
            await _dialogs.CopyTextAsync(DisplayText);
        }
    }

    [RelayCommand]
    private async Task SaveToFile()
    {
        if (_response is null)
        {
            return;
        }

        var ext = MimeTypes.ExtensionFor(_response.ContentType);
        var title = _response.IsBodyTruncated ? "Save truncated response" : "Save response";
        if (await _dialogs.SaveFileAsync(title, SuggestedFileName(_response), ext) is { } path)
        {
            await WriteToFileAsync(path);
        }
    }

    /// <summary>Writes the response body to <paramref name="path"/>. When that fails the reason is shown and this returns false.</summary>
    public async Task<bool> WriteToFileAsync(string path)
    {
        if (_response is not { } response)
        {
            return false;
        }

        return await UserFileWriter.WriteAsync(_dialogs, "Couldn't save the response", path,
            () => File.WriteAllBytesAsync(path, response.Body));
    }

    /// <summary>The name offered when saving <paramref name="response"/>; it says so when only a part of the body is there.</summary>
    internal static string SuggestedFileName(ResponseModel response) =>
        (response.IsBodyTruncated ? "response-truncated" : "response") + MimeTypes.ExtensionFor(response.ContentType);

    /// <summary>Headers and body together; for a truncated body, how much of it there is.</summary>
    private static string DescribeSize(ResponseModel response)
    {
        // A saved response whose body wasn't kept has nothing to give the size of.
        if (!response.IsBodyTruncated || response.BodySize == 0)
        {
            return ByteSizeText.Format(response.TotalSize);
        }

        return response.FullBodySize is null ? $"first {ByteSizeText.Format(response.BodySize)}" : DescribeBodySize(response);
    }

    private static string DescribeBodySize(ResponseModel response) =>
        response.FullBodySize is { } fullSize
            ? $"{ByteSizeText.Format(response.BodySize)} of {ByteSizeText.Format(fullSize)}"
            : ByteSizeText.Format(response.BodySize);

    private static string DescribeTruncation(ResponseModel response)
    {
        if (!response.IsBodyTruncated)
        {
            return "";
        }

        var fullSize = response.FullBodySize is { } size ? $"\nFull size: {ByteSizeText.Format(size)}" : "";
        return $"The body is larger than the max response size in Settings, so only its start was read.{fullSize}";
    }

    public static string FormatDuration(TimeSpan time) =>
        time.TotalMilliseconds < 1000 ? $"{time.TotalMilliseconds:0} ms" : $"{time.TotalSeconds:0.00} s";
}
