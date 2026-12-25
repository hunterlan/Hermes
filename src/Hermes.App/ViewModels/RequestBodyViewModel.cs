using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.Core.Formatting;
using Hermes.Core.Models;
using Hermes.Core.Requests;

namespace Hermes.App.ViewModels;

/// <summary>The body of a request: its mode, the raw text, the form tables and the binary file.</summary>
public sealed partial class RequestBodyViewModel : ObservableObject
{
    private const string FilePickerTitle = "Select file";

    private readonly DialogService _dialogs;
    private bool _loading;

    // Preserved, not editable in the UI.
    private string? _unsupportedBodyJson;

    public static IReadOnlyList<Option<BodyMode>> BodyModes { get; } =
    [
        new("none", BodyMode.None),
        new("form-data", BodyMode.FormData),
        new("x-www-form-urlencoded", BodyMode.UrlEncoded),
        new("raw", BodyMode.Raw),
        new("binary", BodyMode.Binary),
    ];

    public static IReadOnlyList<Option<RawLanguage>> RawLanguages { get; } =
    [
        new("Text", RawLanguage.Text),
        new("JavaScript", RawLanguage.JavaScript),
        new("JSON", RawLanguage.Json),
        new("HTML", RawLanguage.Html),
        new("XML", RawLanguage.Xml),
    ];

    /// <param name="dialogs">Opens the file picker for form-data files and the binary body.</param>
    public RequestBodyViewModel(DialogService dialogs)
    {
        _dialogs = dialogs;
        FormData.Changed += RaiseChanged;
        UrlEncoded.Changed += RaiseChanged;
        FormData.PickFile = () => dialogs.PickFileAsync(FilePickerTitle);
    }

    /// <summary>Raised when the user changes anything in the body; not while it is being loaded.</summary>
    public event Action? Changed;

    /// <summary>Raised when the user picks another body mode; not while the body is being loaded.</summary>
    public event Action? ModeChanged;

    public KeyValueListViewModel FormData { get; } = new(allowFiles: true);
    public KeyValueListViewModel UrlEncoded { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(HasBody))]
    [NotifyPropertyChangedFor(nameof(IsBodyNone))]
    [NotifyPropertyChangedFor(nameof(IsBodyFormData))]
    [NotifyPropertyChangedFor(nameof(IsBodyUrlEncoded))]
    [NotifyPropertyChangedFor(nameof(IsBodyRaw))]
    [NotifyPropertyChangedFor(nameof(IsBodyBinary))]
    [NotifyPropertyChangedFor(nameof(HasUnsupportedBody))]
    public partial Option<BodyMode> SelectedBodyMode { get; set; } = BodyModes[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(RawEditorLanguage))]
    public partial Option<RawLanguage> SelectedRawLanguage { get; set; } = RawLanguages[2];

    [ObservableProperty] public partial string RawBody { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BinaryFileLabel))]
    [NotifyPropertyChangedFor(nameof(HasUnconfirmedBinaryFile))]
    [NotifyPropertyChangedFor(nameof(UnconfirmedBinaryFilePath))]
    public partial string? BinaryFilePath { get; set; }

    /// <summary>Set while the binary file's path is one that came from an import; picking a file clears it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnconfirmedBinaryFile))]
    [NotifyPropertyChangedFor(nameof(UnconfirmedBinaryFilePath))]
    public partial ImportedFile? ImportedBinaryFile { get; set; }

    public bool HasBody => SelectedBodyMode.Value != BodyMode.None;
    public bool IsBodyNone => SelectedBodyMode.Value == BodyMode.None;
    public bool IsBodyFormData => SelectedBodyMode.Value == BodyMode.FormData;
    public bool IsBodyUrlEncoded => SelectedBodyMode.Value == BodyMode.UrlEncoded;
    public bool IsBodyRaw => SelectedBodyMode.Value == BodyMode.Raw;
    public bool IsBodyBinary => SelectedBodyMode.Value == BodyMode.Binary;

    /// <summary>A body of a mode Hermes can't edit (e.g. GraphQL) is kept for export; shown only while the mode is "none".</summary>
    public bool HasUnsupportedBody => _unsupportedBodyJson is not null && IsBodyNone;

    /// <summary>What the Body section shows next to its title: the mode, or the language for a raw body.</summary>
    public string Summary => IsBodyRaw ? SelectedRawLanguage.Label : SelectedBodyMode.Label;

    public string RawEditorLanguage => SelectedRawLanguage.Value switch
    {
        RawLanguage.Json => "json",
        RawLanguage.Xml => "xml",
        RawLanguage.Html => "html",
        RawLanguage.JavaScript => "javascript",
        _ => "text",
    };

    public bool HasUnconfirmedBinaryFile => UnconfirmedBinaryFilePath is not null;

    public string BinaryFileLabel => string.IsNullOrEmpty(BinaryFilePath) ? "No file selected" : Path.GetFileName(BinaryFilePath);

    /// <summary>The full path of an imported file until it is confirmed; null otherwise.</summary>
    public string? UnconfirmedBinaryFilePath => ImportedBinaryFile is { } file ? ImportedFilePaths.UnconfirmedPathOf(file, BinaryFilePath ?? "") : null;

    /// <summary>Replaces the body with <paramref name="body"/> without raising <see cref="Changed"/>.</summary>
    public void Load(RequestBody body)
    {
        _loading = true;
        SelectedBodyMode = BodyModes.First(mode => mode.Value == body.Mode);
        SelectedRawLanguage = RawLanguages.First(language => language.Value == body.RawLanguage);
        RawBody = body.Raw;
        FormData.Load(body.FormData);
        UrlEncoded.Load(body.UrlEncoded);
        BinaryFilePath = body.BinaryFilePath;
        ImportedBinaryFile = body.ImportedBinaryFile;
        _unsupportedBodyJson = body.UnsupportedJson;
        _loading = false;
        OnPropertyChanged(nameof(HasUnsupportedBody));
    }

    public RequestBody ToModel() => new()
    {
        Mode = SelectedBodyMode.Value,
        Raw = RawBody,
        RawLanguage = SelectedRawLanguage.Value,
        FormData = FormData.ToModels(),
        UrlEncoded = UrlEncoded.ToModels(),
        BinaryFilePath = BinaryFilePath,
        ImportedBinaryFile = ImportedBinaryFile,
        UnsupportedJson = _unsupportedBodyJson,
    };

    /// <summary>True when the body's file field, or a form-data file row, holds exactly <paramref name="path"/>.</summary>
    public bool HoldsFilePath(string? path) => BinaryFieldHolds(path) || FormDataFileRowsHolding(path).Any();

    /// <summary>
    /// Puts <paramref name="picked"/> in place of the file that couldn't be read, but only where that exact path is
    /// written. When no field holds it (it came from a variable), nothing is overwritten.
    /// </summary>
    /// <returns>True when a field was replaced.</returns>
    public bool UseChosenBodyFile(string picked, string? unreadablePath)
    {
        var replaced = false;
        if (BinaryFieldHolds(unreadablePath))
        {
            UsePickedBinaryFile(picked);
            replaced = true;
        }

        foreach (var row in FormDataFileRowsHolding(unreadablePath).ToList())
        {
            row.UsePickedFile(picked);
            replaced = true;
        }
        return replaced;
    }

    /// <summary>Records the user's yes on the fields that are written as one of <paramref name="uploads"/>.</summary>
    public void ConfirmUploads(IReadOnlyList<ImportedUpload> uploads)
    {
        foreach (var upload in uploads)
        {
            var confirmed = new ImportedFile(upload.FullPath);
            if (ImportedBinaryFile is not null && BinaryFilePath == upload.WrittenPath)
            {
                ImportedBinaryFile = confirmed;
            }

            foreach (var row in FormData.Rows.Where(r => r.ImportedFile is not null && r.Value == upload.WrittenPath).ToList())
            {
                row.ImportedFile = confirmed;
            }
        }
    }

    /// <summary>A file the user chose is theirs, even when it is the one the import named.</summary>
    public void UsePickedBinaryFile(string path)
    {
        BinaryFilePath = path;
        ImportedBinaryFile = null;
    }

    /// <summary>The one rule for the binary body: its file field holds exactly <paramref name="path"/>.</summary>
    private bool BinaryFieldHolds(string? path) => IsBodyBinary && BinaryFilePath == path;

    /// <summary>The one rule for form data: the file rows whose value is exactly <paramref name="path"/>.</summary>
    private IEnumerable<KeyValueRowViewModel> FormDataFileRowsHolding(string? path) => IsBodyBinary
        ? []
        : FormData.Rows.Where(row => row.IsFile && row.Value == path);

    partial void OnSelectedBodyModeChanged(Option<BodyMode> value)
    {
        if (!_loading)
        {
            ModeChanged?.Invoke();
        }

        RaiseChanged();
    }

    partial void OnSelectedRawLanguageChanged(Option<RawLanguage> value) => RaiseChanged();

    partial void OnRawBodyChanged(string value) => RaiseChanged();

    partial void OnBinaryFilePathChanged(string? value) => RaiseChanged();

    partial void OnImportedBinaryFileChanged(ImportedFile? value) => RaiseChanged();

    private void RaiseChanged()
    {
        if (!_loading)
        {
            Changed?.Invoke();
        }
    }

    [RelayCommand]
    private void SetBodyMode(BodyMode mode) => SelectedBodyMode = BodyModes.First(m => m.Value == mode);

    [RelayCommand]
    private void Beautify()
    {
        switch (SelectedRawLanguage.Value)
        {
            case RawLanguage.Json:
                RawBody = JsonFormatter.Format(RawBody);
                break;
            case RawLanguage.Xml or RawLanguage.Html:
                if (XmlFormatter.TryFormat(RawBody, out var xml))
                {
                    RawBody = xml;
                }

                break;
        }
    }

    [RelayCommand]
    private async Task SelectBinaryFile()
    {
        if (await _dialogs.PickFileAsync(FilePickerTitle) is { } path)
        {
            UsePickedBinaryFile(path);
        }
    }
}
