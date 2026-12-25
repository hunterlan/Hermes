using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Models;
using Hermes.Core.Serialization;

namespace Hermes.App.ViewModels;

public sealed partial class EnvironmentTabViewModel : TabViewModelBase
{
    private readonly EnvironmentModel _environment;
    private string _snapshot;
    private bool _loading;

    // What the tab shows of the environment's own fields, to tell what the user changed from what changed elsewhere.
    private string _loadedName = "";
    private bool _loadedConfirmBeforeSend;
    private EnvironmentColor _loadedColor;

    public EnvironmentTabViewModel(TabServices services, EnvironmentModel environment) : base(services)
    {
        _environment = environment;
        Variables.Changed += UpdateDirty;
        Load();
        _snapshot = Snapshot();
    }

    public override SessionTabKind Kind => SessionTabKind.Environment;
    public override Guid EntityId => _environment.Id;
    public override string KindIconKey => IsGlobals ? "IconGlobals" : "IconEnvironment";
    public override string KindName => IsGlobals ? "Globals" : "Environment";

    public bool IsGlobals => _environment == Services.Workspace.Globals;
    public bool CanRename => !IsGlobals;

    public VariableListViewModel Variables { get; } = new();

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial bool ConfirmBeforeSend { get; set; }
    [ObservableProperty] public partial EnvironmentColor Color { get; set; }

    /// <summary>The editor's swatch row: no colour first, then the eight colours.</summary>
    public IReadOnlyList<EnvironmentColor> ColorChoices { get; } = Enum.GetValues<EnvironmentColor>();

    public bool IsActiveEnvironment => Services.Workspace.ActiveEnvironment == _environment;

    private void Load()
    {
        _loading = true;
        Name = _environment.Name;
        Title = _environment.Name;
        ConfirmBeforeSend = _environment.ConfirmBeforeSend;
        Color = _environment.Color;
        Variables.Load(_environment.Variables);
        RememberLoadedFields();
        _loading = false;
    }

    private void RememberLoadedFields()
    {
        _loadedName = Name;
        _loadedConfirmBeforeSend = ConfirmBeforeSend;
        _loadedColor = Color;
    }

    /// <summary>True when the environment was changed elsewhere (the matrix, a rename) after this tab loaded it.</summary>
    private bool IsOutOfDate() =>
        _loadedName != _environment.Name || _loadedConfirmBeforeSend != _environment.ConfirmBeforeSend
        || _loadedColor != _environment.Color || Variables.IsOutOfDate(_environment.Variables);

    private string Snapshot() => ModelCloner.Serialize(new EnvironmentModel
    {
        Id = _environment.Id,
        Name = Name,
        Variables = Variables.ToModels(),
        ConfirmBeforeSend = ConfirmBeforeSend,
        Color = Color,
    });

    partial void OnConfirmBeforeSendChanged(bool value) => UpdateDirty();

    partial void OnColorChanged(EnvironmentColor value) => UpdateDirty();

    private void UpdateDirty()
    {
        if (!_loading)
        {
            IsDirty = Snapshot() != _snapshot;
        }
    }

    partial void OnNameChanged(string value)
    {
        Title = value;
        UpdateDirty();
    }

    public override async Task<bool> SaveAsync()
    {
        // Only what the user changed in the tab is written, over the environment as it is now. A change made
        // elsewhere (the matrix) to anything the tab didn't touch stays; where both changed the same field, the tab
        // wins. See VariableListViewModel.Merge for the variables.
        var previousName = _environment.Name;
        var previousConfirmBeforeSend = _environment.ConfirmBeforeSend;
        var previousColor = _environment.Color;
        var previousVariables = _environment.Variables.Select(VariableBackup.Of).ToList();
        var merge = Variables.Merge(_environment.Variables);
        if (!IsGlobals && Name != _loadedName)
        {
            _environment.Name = string.IsNullOrWhiteSpace(Name) ? "New Environment" : Name.Trim();
        }

        if (ConfirmBeforeSend != _loadedConfirmBeforeSend)
        {
            _environment.ConfirmBeforeSend = ConfirmBeforeSend && !IsGlobals;
        }

        if (Color != _loadedColor)
        {
            _environment.Color = IsGlobals ? EnvironmentColor.None : Color;
        }

        _environment.Variables = merge.Variables;
        var savedState = Snapshot();
        if (!await WriteWithRetryAsync(() => Services.Workspace.TrySaveEnvironmentAsync(_environment)))
        {
            // Not on disk, so not in the environment either; the edits stay in the tab.
            (_environment.Name, _environment.ConfirmBeforeSend, _environment.Color) = (previousName, previousConfirmBeforeSend, previousColor);
            _environment.Variables = previousVariables.Select(entry => entry.Restore()).ToList();
            return false;
        }
        var editedWhileSaving = Snapshot() != savedState;
        Variables.MarkSaved(merge);
        Name = _environment.Name;
        RememberLoadedFields();
        if (!editedWhileSaving && IsOutOfDate())
        {
            // The save also carried changes made elsewhere that the tab doesn't show yet.
            Load();
        }
        _snapshot = Snapshot();
        UpdateDirty();
        return true;
    }

    [RelayCommand]
    private Task Save() => SaveAsync();

    [RelayCommand]
    private void SetActive()
    {
        if (!IsGlobals)
        {
            Services.Workspace.ActiveEnvironment = _environment;
        }
    }

    public override void OnVariablesChanged()
    {
        OnPropertyChanged(nameof(IsActiveEnvironment));
        if (!IsDirty && IsOutOfDate())
        {
            Load();
            _snapshot = Snapshot();
        }
    }
}
