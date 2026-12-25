using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Models;
using Hermes.Core.Serialization;

namespace Hermes.App.ViewModels;

/// <summary>Every variable across globals and all environments, edited side by side.</summary>
public sealed partial class EnvironmentMatrixTabViewModel : TabViewModelBase
{
    /// <summary>The matrix is a singleton tab.</summary>
    public static readonly Guid MatrixId = new("6d0b5f0e-1c55-4a8e-9b1f-3c2f1d7a9e01");

    private const double NameColumnWidth = 190;
    private const double UsedByColumnWidth = 110;
    private const double EnvironmentColumnMinWidth = 230;

    private string _snapshot = "";
    private bool _loading;
    private bool _saving;
    private string _loadedFingerprint = "";

    public EnvironmentMatrixTabViewModel(TabServices services, ITabHost host) : base(services, host)
    {
        Title = "Environments";
        Columns.CollectionChanged += (_, _) => OnPropertyChanged(nameof(TableMinWidth));
        Load();
    }

    public override SessionTabKind Kind => SessionTabKind.EnvironmentMatrix;
    public override Guid EntityId => MatrixId;
    public override string KindIconKey => "IconTable";
    public override string KindName => "Environment matrix";

    public ObservableCollection<MatrixColumn> Columns { get; } = [];
    public ObservableCollection<MatrixRow> Rows { get; } = [];

    /// <summary>Narrowest the table can get before it scrolls horizontally: fixed columns plus each environment's minimum.</summary>
    public double TableMinWidth => NameColumnWidth + UsedByColumnWidth + Columns.Count * EnvironmentColumnMinWidth;

    /// <summary>Variables used by requests that would be sent empty or literally in the active environment.</summary>
    [ObservableProperty] public partial string? MissingWarning { get; set; }

    private void Load()
    {
        _loading = true;
        var workspace = Services.Workspace;
        Columns.Clear();
        Columns.Add(new MatrixColumn(workspace.Globals, isGlobals: true, isActive: false));
        foreach (var env in workspace.Environments)
        {
            Columns.Add(new MatrixColumn(env, isGlobals: false, isActive: env == workspace.ActiveEnvironment));
        }

        var usage = VariableUsage.Count(workspace.Collections);
        var names = Columns.SelectMany(c => c.Model.Variables).Select(v => v.Key).Where(k => k.Length > 0)
            .Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.OrdinalIgnoreCase);
        Rows.Clear();
        foreach (var name in names)
        {
            Rows.Add(CreateRow(name, usage.GetValueOrDefault(name)));
        }

        _loading = false;
        _snapshot = Snapshot();
        _loadedFingerprint = Fingerprint();
        UpdateState();
    }

    /// <summary>Everything the grid shows of the environments, to tell whether they changed since it was loaded.</summary>
    private string Fingerprint()
    {
        var workspace = Services.Workspace;
        return string.Join("\n", workspace.Environments.Prepend(workspace.Globals).Select(ModelCloner.Serialize))
            + "\nactive=" + workspace.ActiveEnvironment?.Id;
    }

    /// <summary>
    /// Loads the environments again for a grid with unsaved edits. Only the edits are put back: a changed cell, a
    /// rename, a new row. Everything the user didn't touch shows what is saved now.
    /// </summary>
    private void ReloadKeepingEdits() => ReloadKeepingEditsOf(Rows.ToList());

    private void ReloadKeepingEditsOf(IReadOnlyList<MatrixRow> shown)
    {
        Load();
        _loading = true;
        foreach (var row in shown)
        {
            PutBack(row);
        }

        _loading = false;
        UpdateState();
    }

    private void PutBack(MatrixRow shown)
    {
        var isNew = shown.SavedName is null;
        var renamed = isNew ? shown.Name.Length > 0 : shown.Name != shown.SavedName;
        var editedCells = shown.Cells.Where(c => c.IsEdited).ToList();
        if (!isNew && !renamed && editedCells.Count == 0)
        {
            return;
        }

        var row = isNew ? null : FindRow(shown);
        if (row is null)
        {
            // A new row, or one whose variable was deleted elsewhere: the user's edit of it still counts.
            row = CreateRow(shown.SavedName ?? "", 0);
            Rows.Add(row);
        }

        if (renamed)
        {
            row.Name = shown.Name;
        }

        foreach (var cell in editedCells)
        {
            row.Cells.FirstOrDefault(c => c.Column.Model == cell.Column.Model)?.TakeEditOf(cell);
        }
    }

    // The row of the variables the shown row was made of, found by identity so a rename elsewhere doesn't lose it.
    private MatrixRow? FindRow(MatrixRow shown)
    {
        var sources = shown.Cells.Select(c => c.Source).OfType<Variable>().ToHashSet();
        return Rows.FirstOrDefault(r => r.Cells.Any(c => c.Source is not null && sources.Contains(c.Source)))
            ?? Rows.FirstOrDefault(r => r.SavedName == shown.SavedName);
    }

    private MatrixRow CreateRow(string name, int usedBy)
    {
        var row = new MatrixRow(name, usedBy);
        foreach (var column in Columns)
        {
            row.Cells.Add(new MatrixCell(column, column.Model.Variables.FirstOrDefault(v => v.Key == name), UpdateState));
        }

        row.PropertyChanged += (_, _) => UpdateState();
        return row;
    }

    private void UpdateState()
    {
        if (_loading)
        {
            return;
        }

        IsDirty = Snapshot() != _snapshot;

        var active = Columns.FirstOrDefault(c => c.IsActive);
        var missing = active is null
            ? []
            : Rows.Where(r => r.UsedBy > 0 && r.Name.Length > 0 && !HasValue(r, active) && !HasValue(r, Columns[0])).Select(r => r.Name).ToList();
        MissingWarning = missing.Count == 0
            ? null
            : $"{string.Join(", ", missing)} {(missing.Count == 1 ? "is" : "are")} empty in {active!.Name}. Requests using {(missing.Count == 1 ? "it" : "them")} would be sent without a value; Hermes asks before sending.";

        static bool HasValue(MatrixRow row, MatrixColumn column) =>
            row.Cells.First(c => c.Column == column) is { IsSet: true, Value.Length: > 0 };
    }

    private string Snapshot() =>
        string.Join("\n", Rows.Select(r => r.Name + "=" + string.Join("|", r.Cells.Select(c => c.IsSet ? c.Value : "\0"))));

    [RelayCommand]
    private void AddVariable()
    {
        var row = CreateRow("", 0);
        Rows.Add(row);
        UpdateState();
    }

    public override async Task<bool> SaveAsync()
    {
        RemoveDeletedColumns();
        var edits = Rows.Select(row => new MatrixRowEdits(row)).ToList();
        _saving = true;
        try
        {
            foreach (var column in Columns.ToList())
            {
                // Writing an environment that was deleted in the meantime would bring it back.
                var isDeleted = !column.IsGlobals && !Services.Workspace.Environments.Contains(column.Model);
                if (!isDeleted && !await SaveColumnAsync(column, edits))
                {
                    return false;
                }
            }
        }
        finally
        {
            _saving = false;
        }

        ShowSaved(edits);
        return true;
    }

    /// <summary>Loads what was saved. Edits made while it was written stay, as unsaved ones.</summary>
    private void ShowSaved(IReadOnlyList<MatrixRowEdits> edits)
    {
        _loading = true;
        foreach (var edit in edits.Where(e => e.Name.Length > 0))
        {
            edit.MarkSaved();
        }

        // A row without a name isn't saved. It goes, unless the user went on with it.
        var dropped = edits.Where(e => e.Name.Length == 0 && e.IsUnchanged).Select(e => e.Row).ToHashSet();
        ReloadKeepingEditsOf(Rows.Where(row => !dropped.Contains(row)).ToList());
    }

    private async Task<bool> SaveColumnAsync(MatrixColumn column, IReadOnlyList<MatrixRowEdits> edits)
    {
        var backup = column.Model.Variables.Select(VariableBackup.Of).ToList();
        MatrixEditApplier.Apply(edits, column);
        if (await WriteWithRetryAsync(() => Services.Workspace.TrySaveEnvironmentAsync(column.Model)))
        {
            return true;
        }

        // Not on disk, so not in the environment either. Columns before it are saved; the edits stay in the grid.
        column.Model.Variables = backup.Select(entry => entry.Restore()).ToList();
        return false;
    }

    [RelayCommand]
    private Task Save() => SaveAsync();

    public override void OnVariablesChanged()
    {
        // The matrix saving itself reloads once it is done.
        if (_saving)
        {
            return;
        }

        // Pick up environments added, renamed or edited elsewhere. With unsaved edits the grid is rebuilt only if
        // something changed, since that takes the focus; the edits are kept.
        if (!IsDirty)
        {
            Load();
        }
        else if (Fingerprint() != _loadedFingerprint)
        {
            ReloadKeepingEdits();
        }
    }

    private void RemoveDeletedColumns()
    {
        var workspace = Services.Workspace;
        foreach (var column in Columns.Where(c => !c.IsGlobals && !workspace.Environments.Contains(c.Model)).ToList())
        {
            Columns.Remove(column);
            foreach (var row in Rows)
            {
                row.Cells.Remove(row.Cells.First(c => c.Column == column));
            }
        }
        UpdateState();
    }
}
