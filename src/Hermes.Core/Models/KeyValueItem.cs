namespace Hermes.Core.Models;

/// <summary>A row in a params / headers / form table.</summary>
public sealed class KeyValueItem
{
    public bool Enabled { get; set; } = true;
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string? Description { get; set; }

    /// <summary>Only meaningful for multipart form-data rows.</summary>
    public KeyValueKind Kind { get; set; } = KeyValueKind.Text;

    /// <summary>Set on form-data rows that came from an import; null on rows the user made.</summary>
    public ImportedFile? ImportedFile { get; set; }

    public KeyValueItem() { }

    public KeyValueItem(string key, string value, bool enabled = true)
    {
        Key = key;
        Value = value;
        Enabled = enabled;
    }
}
