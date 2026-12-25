using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hermes.App.Services;
using Hermes.Core.Models;

namespace Hermes.App.ViewModels;

/// <summary>
/// The picker in the header: chooses the environment requests are sent with, and gives a quick look at its variables
/// and the globals.
/// </summary>
public sealed partial class EnvironmentPickerViewModel : ObservableObject
{
    private static readonly IReadOnlySet<string> NoKeys = new HashSet<string>();

    private readonly WorkspaceService _workspace;
    private readonly ITabHost _tabHost;
    private bool _isRefreshing;

    public EnvironmentPickerViewModel(WorkspaceService workspace, ITabHost tabHost)
    {
        _workspace = workspace;
        _tabHost = tabHost;
        _workspace.VariablesChanged += Refresh;
        _workspace.EnvironmentsChanged += Refresh;
        Refresh();
    }

    /// <summary>"No environment", then every environment.</summary>
    public ObservableCollection<EnvironmentOption> Options { get; } = [];

    [ObservableProperty] public partial EnvironmentOption? SelectedOption { get; set; }

    public QuickLookSection QuickLookEnvironment { get; private set; } = new([], 0);
    public QuickLookSection QuickLookGlobals { get; private set; } = new([], 0);
    public string QuickLookEnvironmentTitle => $"{_workspace.ActiveEnvironment?.Name} · {QuickLookEnvironment.Total} {(QuickLookEnvironment.Total == 1 ? "variable" : "variables")}";
    public string QuickLookGlobalsTitle => $"Globals · {QuickLookGlobals.Total}";

    public string ButtonText => _workspace.ActiveEnvironment?.Name ?? "None";
    public bool HasActiveEnvironment => _workspace.ActiveEnvironment is not null;
    public bool AsksBeforeSending => _workspace.ActiveEnvironment?.ConfirmBeforeSend == true;
    public EnvironmentColor ActiveColor => _workspace.ActiveEnvironment?.Color ?? EnvironmentColor.None;

    partial void OnSelectedOptionChanged(EnvironmentOption? value)
    {
        if (!_isRefreshing)
        {
            _workspace.ActiveEnvironment = value?.Model;
        }
    }

    [RelayCommand]
    private async Task EditActiveEnvironment()
    {
        if (_workspace.ActiveEnvironment is { } environment)
        {
            await _tabHost.OpenEnvironmentAsync(environment);
        }
    }

    [RelayCommand]
    private Task EditGlobals() => _tabHost.OpenEnvironmentAsync(_workspace.Globals);

    [RelayCommand]
    private Task OpenMatrix() => _tabHost.OpenEnvironmentMatrixAsync();

    private void Refresh()
    {
        _isRefreshing = true;
        try
        {
            RefreshOptions();
        }
        finally
        {
            _isRefreshing = false;
        }

        var environmentVariables = VisibleVariables(_workspace.ActiveEnvironment);
        var environmentKeys = environmentVariables.Select(variable => variable.Key).ToHashSet(StringComparer.Ordinal);
        QuickLookEnvironment = QuickLookSection.Of(environmentVariables, overriddenKeys: NoKeys);
        QuickLookGlobals = QuickLookSection.Of(VisibleVariables(_workspace.Globals), overriddenKeys: environmentKeys);
        OnPropertyChanged(nameof(QuickLookEnvironment));
        OnPropertyChanged(nameof(QuickLookGlobals));
        OnPropertyChanged(nameof(QuickLookEnvironmentTitle));
        OnPropertyChanged(nameof(QuickLookGlobalsTitle));
        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(HasActiveEnvironment));
        OnPropertyChanged(nameof(AsksBeforeSending));
        OnPropertyChanged(nameof(ActiveColor));
    }

    private void RefreshOptions()
    {
        var active = _workspace.ActiveEnvironment;
        Options.Clear();
        Options.Add(new EnvironmentOption("No environment", null, active is null));
        foreach (var environment in _workspace.Environments)
        {
            Options.Add(new EnvironmentOption(environment.Name, environment, environment == active));
        }

        SelectedOption = Options.FirstOrDefault(option => option.IsActive) ?? Options[0];
    }

    private static List<Variable> VisibleVariables(EnvironmentModel? environment) =>
        environment?.Variables.Where(variable => variable.Enabled && variable.Key.Length > 0).ToList() ?? [];
}
