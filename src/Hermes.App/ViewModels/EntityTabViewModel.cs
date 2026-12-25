using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

/// <summary>
/// A tab that edits one named thing of the workspace: a collection, a folder or an environment. It loads the model,
/// tells whether the tab has unsaved edits, follows a rename made elsewhere, and saves, with undo when that fails.
/// </summary>
public abstract partial class EntityTabViewModel(TabServices services, ITabHost host) : TabViewModelBase(services, host)
{
    private readonly ChangeTracker _changes = new();

    // The name is kept apart from the snapshot: it can change elsewhere while the tab has other unsaved edits.
    private string _savedName = "";
    private int _runningSaves;

    [ObservableProperty] public partial string Name { get; set; } = "";

    /// <summary>The name in the model.</summary>
    protected abstract string ModelName { get; set; }

    /// <summary>The name that is saved when the user left it empty.</summary>
    protected abstract string DefaultName { get; }

    /// <summary>True while a write is running. The model may hold edits then that aren't on disk yet.</summary>
    protected bool IsSaving => _runningSaves > 0;

    /// <summary>Fills the tab's fields from the model, except the name.</summary>
    protected abstract void LoadFields();

    /// <summary>What is in the tab's fields, serialized, except the name.</summary>
    protected abstract string Snapshot();

    /// <summary>Copies the tab's fields into the model, except the name.</summary>
    protected abstract AppliedEdits ApplyEdits();

    /// <summary>Writes the model. Completes with the error, or null when it worked.</summary>
    protected abstract Task<StorageError?> TryWriteAsync();

    /// <summary>Called when the tab was saved.</summary>
    protected virtual void OnSaved() { }

    /// <summary>Shows the model as it is now. Edits in the tab are lost.</summary>
    protected void Load()
    {
        using (_changes.Loading())
        {
            Name = ModelName;
            Title = ModelName;
            LoadFields();
        }

        _savedName = ModelName;
        _changes.MarkSaved(Snapshot());
        UpdateDirty();
    }

    protected void UpdateDirty()
    {
        if (!_changes.IsLoading)
        {
            IsDirty = Name != _savedName || _changes.IsDirty(Snapshot());
        }
    }

    /// <summary>
    /// Shows a name given elsewhere, such as in the sidebar. Other unsaved edits stay, and so does a name the user
    /// typed in the tab.
    /// </summary>
    protected void FollowRename()
    {
        // While saving, the model has the name from this tab, which may still be undone.
        if (IsSaving || ModelName == _savedName)
        {
            return;
        }

        var isNameEdited = Name != _savedName;
        _savedName = ModelName;
        if (!isNameEdited)
        {
            Name = ModelName;
        }

        UpdateDirty();
    }

    public override async Task<bool> SaveAsync()
    {
        // The user can go on editing while the file is written, so what counts as saved is taken before that.
        var editedName = Name;
        var previousName = ModelName;
        var snapshot = Snapshot();
        var edits = ApplyEdits();
        if (Name != _savedName)
        {
            ModelName = string.IsNullOrWhiteSpace(Name) ? DefaultName : Name.Trim();
        }

        if (!await WriteAsync())
        {
            // Not on disk, so not in the model either; the edits stay in the tab.
            edits.Undo();
            ModelName = previousName;
            return false;
        }

        edits.MarkSaved?.Invoke();
        _changes.MarkSaved(snapshot);
        _savedName = ModelName;
        if (Name == editedName)
        {
            // It may have been trimmed or replaced by the default one.
            Name = ModelName;
        }

        UpdateDirty();
        OnSaved();
        return true;
    }

    private async Task<bool> WriteAsync()
    {
        _runningSaves++;
        try
        {
            return await WriteWithRetryAsync(TryWriteAsync);
        }
        finally
        {
            _runningSaves--;
        }
    }

    [RelayCommand]
    private Task Save() => SaveAsync();

    partial void OnNameChanged(string value)
    {
        Title = value;
        UpdateDirty();
    }
}
