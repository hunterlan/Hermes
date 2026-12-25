using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>A workspace whose writes can be held, as a slow disk or a keychain prompt would.</summary>
internal sealed class HeldWrites : IDisposable
{
    private readonly GatedSecretStore _secrets = new();
    private readonly CollectionModel _blocker = new() { Name = "Blocker", Variables = [new Variable("s", "") { Type = VariableType.Secret }] };

    public HeldWrites() => Temp = new TempWorkspace(_secrets);

    public TempWorkspace Temp { get; }

    /// <summary>Holds every write queued from now on, until <see cref="Release"/>.</summary>
    public void Hold()
    {
        _secrets.Gate.Reset();
        // Writes run one at a time, so everything queued after this one waits for the gate too.
        _blocker.Variables[0].Value = Guid.NewGuid().ToString();
        _ = Temp.Workspace.TrySaveCollectionAsync(_blocker);
    }

    public void Release() => _secrets.Gate.Set();

    /// <summary>Saves the tab and runs <paramref name="editMeanwhile"/> before the write can finish.</summary>
    public async Task<bool> SaveAsync(TabViewModelBase tab, Action editMeanwhile)
    {
        Hold();
        var save = tab.SaveAsync();
        Assert.False(save.IsCompleted);
        editMeanwhile();
        Release();
        await UiTestHelpers.WaitUntil(() => save.IsCompleted);
        return await save;
    }

    public void Dispose()
    {
        _secrets.Gate.Set();
        Temp.Dispose();
    }
}
