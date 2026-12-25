using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.Core.Models;
using Hermes.Core.Serialization;
using Hermes.Core.Storage;

namespace Hermes.App.ViewModels;

public sealed partial class EnvironmentTabViewModel : EntityTabViewModel
{
    private readonly EnvironmentModel _environment;

    // What the tab was loaded with, to tell what the user changed from what changed elsewhere.
    private bool _loadedConfirmBeforeSend;
    private EnvironmentColor _loadedColor;

    public EnvironmentTabViewModel(TabServices services, ITabHost host, EnvironmentModel environment) : base(services, host)
    {
        _environment = environment;
        Variables.Changed += UpdateDirty;
        Load();
    }

    public override SessionTabKind Kind => SessionTabKind.Environment;
    public override Guid EntityId => _environment.Id;
    public override string KindIconKey => IsGlobals ? "IconGlobals" : "IconEnvironment";
    public override string KindName => IsGlobals ? "Globals" : "Environment";

    public bool IsGlobals => _environment == Services.Workspace.Globals;
    public bool CanRename => !IsGlobals;

    public VariableListViewModel Variables { get; } = new();

    [ObservableProperty] public partial bool ConfirmBeforeSend { get; set; }
    [ObservableProperty] public partial EnvironmentColor Color { get; set; }

    /// <summary>The editor's swatch row: no colour first, then the eight colours.</summary>
    public IReadOnlyList<EnvironmentColor> ColorChoices { get; } = Enum.GetValues<EnvironmentColor>();

    public bool IsActiveEnvironment => Services.Workspace.ActiveEnvironment == _environment;

    protected override string DefaultName => "New Environment";

    protected override string ModelName
    {
        get => _environment.Name;
        set
        {
            if (!IsGlobals)
            {
                _environment.Name = value;
            }
        }
    }

    protected override void LoadFields()
    {
        ConfirmBeforeSend = _loadedConfirmBeforeSend = _environment.ConfirmBeforeSend;
        Color = _loadedColor = _environment.Color;
        Variables.Load(_environment.Variables);
    }

    /// <summary>True when the environment was changed elsewhere (the matrix) after this tab loaded it.</summary>
    private bool IsOutOfDate() =>
        _loadedConfirmBeforeSend != _environment.ConfirmBeforeSend || _loadedColor != _environment.Color
        || Variables.IsOutOfDate(_environment.Variables);

    protected override string Snapshot() => ModelCloner.Serialize(new EnvironmentModel
    {
        Id = _environment.Id,
        Variables = Variables.ToModels(),
        ConfirmBeforeSend = ConfirmBeforeSend,
        Color = Color,
    });

    partial void OnConfirmBeforeSendChanged(bool value) => UpdateDirty();

    partial void OnColorChanged(EnvironmentColor value) => UpdateDirty();

    /// <summary>
    /// Only what the user changed in the tab is written, over the environment as it is now. A change made elsewhere
    /// (the matrix) to anything the tab didn't touch stays; where both changed the same field, the tab wins. See
    /// <see cref="VariableListViewModel.Merge"/> for the variables.
    /// </summary>
    protected override AppliedEdits ApplyEdits()
    {
        var (previousConfirmBeforeSend, previousColor) = (_environment.ConfirmBeforeSend, _environment.Color);
        var previousVariables = _environment.Variables.Select(VariableBackup.Of).ToList();
        var merge = Variables.Merge(_environment.Variables);
        _environment.Variables = merge.Variables;
        var (confirmBeforeSend, color) = (ConfirmBeforeSend, Color);
        if (confirmBeforeSend != _loadedConfirmBeforeSend)
        {
            _environment.ConfirmBeforeSend = confirmBeforeSend && !IsGlobals;
        }

        if (color != _loadedColor)
        {
            _environment.Color = IsGlobals ? EnvironmentColor.None : color;
        }

        return new AppliedEdits(
            Undo: () =>
            {
                (_environment.ConfirmBeforeSend, _environment.Color) = (previousConfirmBeforeSend, previousColor);
                _environment.Variables = previousVariables.Select(entry => entry.Restore()).ToList();
            },
            MarkSaved: () =>
            {
                (_loadedConfirmBeforeSend, _loadedColor) = (confirmBeforeSend, color);
                Variables.MarkSaved(merge);
            });
    }

    protected override Task<StorageError?> TryWriteAsync() => Services.Workspace.TrySaveEnvironmentAsync(_environment);

    // The save also carried changes made elsewhere that the tab doesn't show yet.
    protected override void OnSaved() => ReloadIfOutOfDate();

    private void ReloadIfOutOfDate()
    {
        if (!IsDirty && !IsSaving && IsOutOfDate())
        {
            Load();
        }
    }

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
        FollowRename();
        ReloadIfOutOfDate();
    }
}
