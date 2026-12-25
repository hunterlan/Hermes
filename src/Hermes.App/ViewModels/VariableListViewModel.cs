using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>Editable variables table (environment, globals, collection variables).</summary>
public sealed partial class VariableListViewModel : ObservableObject
{
    private bool _loading;

    // What the table was loaded with, including rows the user has since deleted.
    private List<VariableBackup> _loaded = [];

    public VariableListViewModel() => AddPlaceholder();

    public ObservableCollection<VariableRowViewModel> Rows { get; } = [];

    [ObservableProperty] public partial string Filter { get; set; } = "";

    public event Action? Changed;

    public void Load(IEnumerable<Variable> variables)
    {
        _loading = true;
        Rows.Clear();
        _loaded = variables.Select(VariableBackup.Of).ToList();
        foreach (var loaded in _loaded)
        {
            var v = loaded.Variable;
            Rows.Add(new VariableRowViewModel(this)
            {
                Loaded = loaded,
                Enabled = v.Enabled,
                Key = v.Key,
                InitialValue = v.Value,
                CurrentValue = v.CurrentValue ?? v.Value,
                IsSecret = v.Type == VariableType.Secret,
            });
        }
        AddPlaceholder();
        _loading = false;
    }

    /// <summary>True when the variables differ from what the table was loaded with, so the table shows old values.</summary>
    internal bool IsOutOfDate(IReadOnlyList<Variable> current) =>
        current.Count != _loaded.Count || _loaded.Where((loaded, index) => loaded.Variable != current[index] || !loaded.IsUnchanged).Any();

    /// <summary>
    /// Writes what the user changed in the table over <paramref name="current"/>, the variables as they are now, and
    /// leaves everything else as it is. Variables are matched by identity, never by key, since a key can occur twice.
    /// An edit field by field wins over a change made elsewhere to the same field. A deleted row deletes its
    /// variable. A variable deleted elsewhere only comes back if the user edited its row.
    /// </summary>
    internal VariableMerge Merge(IEnumerable<Variable> current)
    {
        var merged = current.ToList();
        var mergedRows = new List<MergedVariableRow>();
        var rows = Rows.Where(r => !r.IsPlaceholder).ToList();
        foreach (var row in rows)
        {
            var shown = row.ToModel();
            var variable = row.Loaded is { } loaded && merged.Contains(loaded.Variable) ? loaded.Variable : null;
            if (variable is not null)
            {
                row.ApplyEditsTo(variable);
            }
            else if (row.IsEdited)
            {
                variable = shown;
                merged.Add(variable);
            }
            else
            {
                // Deleted elsewhere and not edited here, so it stays deleted.
                mergedRows.Add(new MergedVariableRow(row, row.Loaded!));
                continue;
            }

            mergedRows.Add(new MergedVariableRow(row, VariableBackup.Showing(variable, shown)));
        }

        var deleted = _loaded.Select(l => l.Variable).Except(rows.Where(r => r.Loaded is not null).Select(r => r.Loaded!.Variable));
        merged.RemoveAll(deleted.ToHashSet().Contains);
        return new VariableMerge(merged, mergedRows);
    }

    /// <summary>
    /// Remembers a merge as saved: each row now stands for the variable it was written to, as the row showed it. A row
    /// edited, added or deleted since the merge stays unsaved.
    /// </summary>
    internal void MarkSaved(VariableMerge merge)
    {
        foreach (var merged in merge.Rows)
        {
            merged.Row.Loaded = merged.Shown;
        }

        _loaded = merge.Rows.Select(merged => merged.Shown).ToList();
    }

    public List<Variable> ToModels() => Rows.Where(r => !r.IsPlaceholder).Select(r => r.ToModel()).ToList();

    internal void OnRowChanged(VariableRowViewModel row)
    {
        if (_loading)
        {
            return;
        }

        if (row.IsPlaceholder && (row.Key.Length > 0 || row.InitialValue.Length > 0 || row.CurrentValue.Length > 0))
        {
            row.IsPlaceholder = false;
            AddPlaceholder();
        }
        Changed?.Invoke();
    }

    internal void Remove(VariableRowViewModel row)
    {
        if (row.IsPlaceholder)
        {
            return;
        }

        Rows.Remove(row);
        Changed?.Invoke();
    }

    private void AddPlaceholder()
    {
        var wasLoading = _loading;
        _loading = true;
        Rows.Add(new VariableRowViewModel(this) { IsPlaceholder = true });
        _loading = wasLoading;
    }

    /// <summary>Resets every current value to its initial value (Postman's "Reset all").</summary>
    [RelayCommand]
    private void ResetCurrentValues()
    {
        foreach (var row in Rows.Where(r => !r.IsPlaceholder))
        {
            row.CurrentValue = row.InitialValue;
        }
    }
}
