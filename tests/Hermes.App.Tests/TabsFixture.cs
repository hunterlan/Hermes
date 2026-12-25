using Hermes.App.ViewModels;
using Hermes.Core.Models;

namespace Hermes.App.Tests;

/// <summary>The tabs, their host, the closing rules and the session over a temp workspace, without a window.</summary>
internal sealed class TabsFixture : IDisposable
{
    public TempWorkspace Temp { get; } = new();
    public TabsViewModel Tabs { get; }
    public TabClosingViewModel Closing { get; }
    public TabHostViewModel Host { get; }
    public SessionViewModel Session { get; }

    /// <param name="showTabs">False for single-tab mode. Set in memory only, so the settings file stays as it is.</param>
    public TabsFixture(bool showTabs = true)
    {
        Temp.Settings.Current.ShowTabs = showTabs;
        var services = RequestTabTestServices.Create(Temp);
        Tabs = new TabsViewModel(services.Workspace, services.Settings);
        Closing = new TabClosingViewModel(Tabs, services.Dialogs);
        Host = new TabHostViewModel(services, Tabs, Closing);
        Session = new SessionViewModel(services.Workspace, services.Dialogs, Tabs, Host);
    }

    /// <summary>Opens a blank request in a tab with this title.</summary>
    public async Task<TabViewModelBase> OpenBlankAsync(string title)
    {
        await Host.NewRequestCommand.ExecuteAsync(null);
        var tab = Tabs.ActiveTab!;
        tab.Title = title;
        return tab;
    }

    /// <summary>The titles in the order of the strip.</summary>
    public string Titles => string.Join(" ", Tabs.Items.Select(tab => tab.Title));

    public async Task<HttpRequestModel> AddRequestAsync(CollectionModel collection, string name)
    {
        var request = new HttpRequestModel { Name = name };
        collection.Items.Add(request);
        await Temp.Workspace.SaveCollectionAsync(collection);
        return request;
    }

    public void Dispose()
    {
        Tabs.Dispose();
        Temp.Dispose();
    }
}
