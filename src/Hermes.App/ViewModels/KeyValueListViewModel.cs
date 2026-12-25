using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>Editable table of key/value rows (params, headers, form fields, path variables).</summary>
public sealed partial class KeyValueListViewModel : ObservableObject
{
    private bool _loading;

    public KeyValueListViewModel(bool allowFiles = false, bool keysReadOnly = false)
    {
        AllowFiles = allowFiles;
        KeysReadOnly = keysReadOnly;
        if (!keysReadOnly)
        {
            AddPlaceholder();
        }
    }

    public ObservableCollection<KeyValueRowViewModel> Rows { get; } = [];
    public bool AllowFiles { get; }
    public bool KeysReadOnly { get; }

    public Func<Task<string?>>? PickFile { get; set; }

    /// <summary>
    /// Opt-in for header tables: a row whose key is a sensitive header name (Authorization, Cookie, ...) shows its
    /// value masked until revealed. Params and form tables leave it off.
    /// </summary>
    public bool MasksSensitiveKeys { get; init; }

    /// <summary>Copies text to the clipboard, for the copy button of a sensitive row.</summary>
    public Func<string, Task>? CopyText { get; set; }

    /// <summary>Masks every revealed value again.</summary>
    public void HideRevealedValues()
    {
        foreach (var row in Rows)
        {
            row.Sensitive.Hide();
        }
    }

    [ObservableProperty] public partial bool IsBulkEdit { get; set; }
    [ObservableProperty] public partial string BulkText { get; set; } = "";

    /// <summary>Number of enabled, non-empty rows (shown as a badge on the tab header).</summary>
    public int ActiveCount => Rows.Count(r => !r.IsPlaceholder && r.Enabled && r.Key.Length > 0);

    public string CountBadge => ActiveCount > 0 ? $" ({ActiveCount})" : "";

    public event Action? Changed;

    public void Load(IEnumerable<KeyValueItem> items)
    {
        _loading = true;
        Rows.Clear();
        foreach (var item in items)
        {
            Rows.Add(new KeyValueRowViewModel(this)
            {
                Enabled = item.Enabled,
                Key = item.Key,
                Value = item.Value,
                Description = item.Description ?? "",
                IsFile = item.Kind == KeyValueKind.File,
                ImportedFile = item.ImportedFile,
            });
        }
        if (!KeysReadOnly)
        {
            AddPlaceholder();
        }

        _loading = false;
        RaiseCounts();
    }

    /// <summary>
    /// Sets the notes after the keys. <paramref name="tags"/> has one entry per row of <see cref="ToModels"/>, in
    /// order; the placeholder row has none.
    /// </summary>
    public void SetRowTags(IReadOnlyList<RowTag> tags)
    {
        var rows = Rows.Where(r => !r.IsPlaceholder).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            var (tag, warning) = i < tags.Count ? tags[i] : new RowTag("", "");
            rows[i].TagText = tag;
            rows[i].WarningTagText = warning;
        }
    }

    public List<KeyValueItem> ToModels() => Rows.Where(r => !r.IsPlaceholder).Select(r => r.ToModel()).ToList();

    internal void OnRowChanged(KeyValueRowViewModel row)
    {
        if (_loading)
        {
            return;
        }

        if (row.IsPlaceholder && (row.Key.Length > 0 || row.Value.Length > 0 || row.Description.Length > 0))
        {
            row.IsPlaceholder = false;
            AddPlaceholder();
        }
        RaiseCounts();
        Changed?.Invoke();
    }

    internal void Remove(KeyValueRowViewModel row)
    {
        if (row.IsPlaceholder)
        {
            return;
        }

        Rows.Remove(row);
        RaiseCounts();
        Changed?.Invoke();
    }

    private void AddPlaceholder()
    {
        var wasLoading = _loading;
        _loading = true;
        Rows.Add(new KeyValueRowViewModel(this) { IsPlaceholder = true, Enabled = true });
        _loading = wasLoading;
    }

    private void RaiseCounts()
    {
        OnPropertyChanged(nameof(ActiveCount));
        OnPropertyChanged(nameof(CountBadge));
    }

    // ---- bulk edit: one "key:value" per line, "//" prefix = disabled ----

    partial void OnIsBulkEditChanged(bool value)
    {
        if (value)
        {
            var sb = new StringBuilder();
            foreach (var row in Rows.Where(r => !r.IsPlaceholder))
            {
                sb.Append(row.Enabled ? "" : "//").Append(row.Key).Append(':').Append(row.Value).Append('\n');
            }

            BulkText = sb.ToString();
        }
        else
        {
            ApplyBulkText(ParseBulkText(BulkText));
            Changed?.Invoke();
        }
    }

    private static List<KeyValueItem> ParseBulkText(string text)
    {
        var items = new List<KeyValueItem>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Trim().Length == 0)
            {
                continue;
            }

            var enabled = !line.StartsWith("//", StringComparison.Ordinal);
            if (!enabled)
            {
                line = line[2..];
            }

            var colon = line.IndexOf(':');
            items.Add(colon < 0
                ? new KeyValueItem(line.Trim(), "", enabled)
                : new KeyValueItem(line[..colon].Trim(), line[(colon + 1)..].TrimStart(), enabled));
        }
        return items;
    }

    /// <summary>
    /// Lines are matched to rows by key, in order (the second "a" line to the second "a" row), so a row keeps what
    /// the text doesn't show: its description and whether it's a file. The import mark stays with the row, and also
    /// follows an imported value to another line.
    /// </summary>
    private void ApplyBulkText(List<KeyValueItem> lines)
    {
        // Keys are trimmed in the text, so rows are matched by their trimmed key.
        var rowsByKey = Rows.Where(r => !r.IsPlaceholder).GroupBy(r => r.Key.Trim(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => new Queue<KeyValueRowViewModel>(g), StringComparer.Ordinal);
        var imported = Rows.Where(r => r.ImportedFile is not null).ToList();
        foreach (var line in lines)
        {
            line.ImportedFile = imported.FirstOrDefault(r => r.Value == line.Value)?.ImportedFile;
            if (rowsByKey.GetValueOrDefault(line.Key) is { Count: > 0 } rows)
            {
                var row = rows.Dequeue().ToModel();
                line.Description = row.Description;
                line.Kind = row.Kind;
                line.ImportedFile = row.ImportedFile ?? line.ImportedFile;
            }
        }
        Load(lines);
    }

    [RelayCommand]
    private void ToggleBulkEdit() => IsBulkEdit = !IsBulkEdit;
}
