namespace Hermes.Core.Models;

public sealed class RequestBody
{
    public BodyMode Mode { get; set; } = BodyMode.None;
    public string Raw { get; set; } = "";
    public RawLanguage RawLanguage { get; set; } = RawLanguage.Json;
    public List<KeyValueItem> FormData { get; set; } = [];
    public List<KeyValueItem> UrlEncoded { get; set; } = [];
    public string? BinaryFilePath { get; set; }

    /// <summary>Set when <see cref="BinaryFilePath"/> came from an import.</summary>
    public ImportedFile? ImportedBinaryFile { get; set; }

    /// <summary>
    /// Body of a mode Hermes doesn't support (e.g. GraphQL from a Postman import), kept verbatim
    /// so exporting doesn't lose it.
    /// </summary>
    public string? UnsupportedJson { get; set; }

    public static string ContentTypeFor(RawLanguage language) => language switch
    {
        RawLanguage.Json => "application/json",
        RawLanguage.Xml => "application/xml",
        RawLanguage.Html => "text/html",
        RawLanguage.JavaScript => "application/javascript",
        _ => "text/plain",
    };

    /// <summary>Records the user's yes on every imported field that is written as one of <paramref name="uploads"/>.</summary>
    /// <returns>True when a field was changed.</returns>
    public bool ConfirmUploads(IReadOnlyList<ImportedUpload> uploads)
    {
        var changed = false;
        foreach (var upload in uploads)
        {
            var confirmed = new ImportedFile(upload.FullPath);
            if (ImportedBinaryFile is not null && BinaryFilePath == upload.WrittenPath)
            {
                ImportedBinaryFile = confirmed;
                changed = true;
            }
            foreach (var field in FormData.Where(f => f.ImportedFile is not null && f.Value == upload.WrittenPath))
            {
                field.ImportedFile = confirmed;
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>Whether any field holds a yes of the user's.</summary>
    public bool HasConfirmations() =>
        ImportedBinaryFile?.ConfirmedPath is not null || FormData.Any(f => f.ImportedFile?.ConfirmedPath is not null);

    /// <summary>Drops the user's yes from every imported field; they stay marked as imported.</summary>
    public void ForgetConfirmations()
    {
        if (ImportedBinaryFile is not null)
        {
            ImportedBinaryFile = new ImportedFile();
        }

        foreach (var field in FormData.Where(f => f.ImportedFile is not null))
        {
            field.ImportedFile = new ImportedFile();
        }
    }
}
