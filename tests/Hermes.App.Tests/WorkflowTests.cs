using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Http;
using Hermes.Core.Import;
using Hermes.Core.Models;
using Hermes.Core.Requests;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

public class WorkflowTests
{
    private static WorkspaceService Workspace => App.Services.GetRequiredService<WorkspaceService>();
    private static TabServices TabServices => App.Services.GetRequiredService<TabServices>();

    private const string PostmanCollection = """
        {
          "info": { "name": "Imported API", "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json" },
          "variable": [{ "key": "base", "value": "https://api.example.com" }],
          "item": [
            { "name": "Users", "item": [
              { "name": "List users", "request": { "method": "GET", "url": "{{base}}/users?page=1" } },
              { "name": "Create user", "request": { "method": "POST", "url": "{{base}}/users",
                "body": { "mode": "raw", "raw": "{\"name\":\"Ada\"}", "options": { "raw": { "language": "json" } } } } }
            ] }
          ]
        }
        """;

    [AvaloniaFact]
    public async Task Import_adds_collection_and_opens_curl_requests()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var result = new ImportResult();
        ImportService.ImportText(PostmanCollection, result);
        ImportService.ImportText("curl https://api.example.com/health -H 'X-Trace: 1'", result);

        await vm.ApplyImportAsync(result);

        var collection = Assert.Single(Workspace.Collections, c => c.Id == result.Collections[0].Id);
        Assert.Equal("Imported API", collection.Name);
        var tab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
        Assert.Equal("https://api.example.com/health", tab.UrlEditor.Url);
        Assert.True(tab.IsDirty);

        // Open the imported POST request: body and collection variables come along.
        var create = (HttpRequestModel)((FolderModel)collection.Items[0]).Items[1];
        await vm.TabHost.OpenRequestAsync(create);
        var createTab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
        Assert.True(createTab.Body.IsBodyRaw);
        Assert.Equal("{\"name\":\"Ada\"}", createTab.Body.RawBody);
        Assert.True(createTab.Preview.Variables.TryGet("base", out var baseUrl));
        Assert.Equal("https://api.example.com", baseUrl);
        Assert.True(createTab.Sections.IsBodySectionVisible);
        UiTestHelpers.Screenshot(window, "20-imported-body");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Session_restores_tabs_and_unsaved_drafts()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var collection = await Workspace.CreateCollectionAsync("Session " + Guid.NewGuid());
        var request = new HttpRequestModel { Name = "Persisted", Url = "https://example.com/a" };
        await Workspace.AddNodeAsync(collection, null, request);

        await vm.TabHost.OpenRequestAsync(request);
        var persistedTab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
        persistedTab.UrlEditor.Url = "https://example.com/changed";
        vm.TabHost.NewRequestCommand.Execute(null);
        var draftTab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
        draftTab.UrlEditor.Url = "https://example.com/draft";
        await vm.TabHost.OpenCollectionAsync(collection);

        await vm.Session.SaveAsync();
        window.Close();

        // A fresh view model (as on next launch) restores from session.json.
        var restored = new MainWindowViewModel(TabServices);
        var restoredPersisted = restored.Tabs.Items.OfType<RequestTabViewModel>().Single(t => t.RequestId == request.Id);
        Assert.Equal("https://example.com/changed", restoredPersisted.UrlEditor.Url);
        Assert.True(restoredPersisted.IsDirty);
        Assert.True(restoredPersisted.IsPersisted);

        var restoredDraft = restored.Tabs.Items.OfType<RequestTabViewModel>().Single(t => t.RequestId == draftTab.RequestId);
        Assert.Equal("https://example.com/draft", restoredDraft.UrlEditor.Url);
        Assert.False(restoredDraft.IsPersisted);

        Assert.Contains(restored.Tabs.Items, t => t is CollectionTabViewModel && t.EntityId == collection.Id);
        Assert.IsType<CollectionTabViewModel>(restored.Tabs.ActiveTab);
    }

    [AvaloniaFact]
    public async Task Session_restores_each_tabs_response_pane()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var collapsedTab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
        collapsedTab.Response.Pane.ResponseSplitRatio = 0.25;
        collapsedTab.Response.Pane.ToggleCollapsedCommand.Execute(null);
        vm.TabHost.NewRequestCommand.Execute(null);
        var splitTab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
        splitTab.Response.Pane.ResponseSplitRatio = 0.7;

        await vm.Session.SaveAsync();
        window.Close();

        var restored = new MainWindowViewModel(TabServices);
        var restoredCollapsed = restored.Tabs.Items.OfType<RequestTabViewModel>().Single(t => t.RequestId == collapsedTab.RequestId);
        Assert.True(restoredCollapsed.Response.Pane.IsResponseCollapsed);
        Assert.Equal(0.25, restoredCollapsed.Response.Pane.ResponseSplitRatio);
        var restoredSplit = restored.Tabs.Items.OfType<RequestTabViewModel>().Single(t => t.RequestId == splitTab.RequestId);
        Assert.False(restoredSplit.Response.Pane.IsResponseCollapsed);
        Assert.Equal(0.7, restoredSplit.Response.Pane.ResponseSplitRatio);
    }

    [AvaloniaFact]
    public async Task Settings_change_layout_and_defaults()
    {
        var settings = App.Services.GetRequiredService<SettingsService>();
        var original = settings.Current;
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        try
        {
            var dialog = new SettingsDialogViewModel(settings, App.Services.GetRequiredService<DialogService>(),
                App.Services.GetRequiredService<HttpClientProvider>(), Workspace.DataDirectory, vm.TabClosing.CloseTabsForTurningTabsOffAsync);
            dialog.SelectedLayout = dialog.Layouts.Single(l => l.Value == ResponseLayout.Horizontal);
            dialog.SelectedTheme = dialog.Themes.Single(t => t.Value == ThemePreference.Light);
            dialog.TimeoutText = "1500";
            await dialog.SaveCommand.ExecuteAsync(null);

            Assert.Equal(ResponseLayout.Horizontal, settings.Current.Layout);
            Assert.Equal(1500, settings.Current.RequestTimeoutMs);

            vm.TabHost.NewRequestCommand.Execute(null);
            var tab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
            tab.UrlEditor.Url = "https://example.com";
            var prepared = RequestPreparer.Prepare(tab.BuildModel(), Workspace.CreateContext(tab.RequestId));
            Assert.Equal(1500, prepared.TimeoutMs);
            UiTestHelpers.Screenshot(window, "21-light-horizontal");
        }
        finally
        {
            // Update() replaced Current with a new object, so the original is untouched.
            await settings.UpdateAsync(original);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Cookie_manager_lists_and_deletes_cookies()
    {
        using var server = new JsonServer();
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        vm.TabHost.NewRequestCommand.Execute(null);
        var tab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
        tab.UrlEditor.Url = server.Url;
        await tab.Sending.SendCommand.ExecuteAsync(null);

        var cookies = new CookieManagerViewModel(App.Services.GetRequiredService<HttpClientProvider>());
        var domain = Assert.Single(cookies.Domains, d => d.Domain == "127.0.0.1");
        var row = Assert.Single(domain.Cookies, c => c.Name == "session");

        cookies.DeleteCommand.Execute(row);
        Assert.DoesNotContain(cookies.Domains, d => d.Domain == "127.0.0.1" && d.Cookies.Any(c => c.Name == "session"));
        window.Close();
    }

    [AvaloniaFact]
    public void Request_preview_leaves_dynamic_variables_as_written()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        try
        {
            vm.TabHost.NewRequestCommand.Execute(null);
            var tab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
            tab.UrlEditor.Url = "https://example.com/items/{{$guid}}";
            tab.ApplyPendingEdits();

            Assert.Equal("https://example.com/items/{{$guid}}", tab.Preview.ResolvedUrl);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("https://example.com/users", false)]
    [InlineData("http://localhost:8080/users", false)]
    [InlineData("https://httpbin.org/redirect-to?url=https://example.com&status_code=302", false)]
    [InlineData("{{baseUrl}}/x", true)]
    [InlineData("{{undefinedVar}}/users", true)]
    [InlineData("https://example.com/users/:id", true)]
    [InlineData("https://example.com/items/{{$guid}}", true)]
    public void Sends_to_line_is_visible_only_when_url_has_substitutions(string url, bool expectedVisible)
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        try
        {
            vm.TabHost.NewRequestCommand.Execute(null);
            var tab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
            tab.UrlEditor.Url = url;

            Assert.Equal(expectedVisible, tab.UrlEditor.HasUrlSubstitutions);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Editing_url_updates_sends_to_visibility_and_raises_property_changed()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        try
        {
            vm.TabHost.NewRequestCommand.Execute(null);
            var tab = Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
            tab.UrlEditor.Url = "https://example.com/users";
            var raised = new List<string?>();
            tab.UrlEditor.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

            tab.UrlEditor.Url = "https://example.com/{{segment}}";
            UiTestHelpers.Pump();
            var resolvedUrlLine = window.GetVisualDescendants().OfType<StackPanel>()
                .First(panel => panel.Name == "ResolvedUrlLine" && ReferenceEquals(panel.DataContext, tab));
            Assert.True(tab.UrlEditor.HasUrlSubstitutions);
            Assert.True(resolvedUrlLine.IsVisible);
            Assert.Contains(nameof(RequestUrlEditorViewModel.HasUrlSubstitutions), raised);

            raised.Clear();
            tab.UrlEditor.Url = "https://example.com/users";
            UiTestHelpers.Pump();
            Assert.False(tab.UrlEditor.HasUrlSubstitutions);
            Assert.False(resolvedUrlLine.IsVisible);
            Assert.Contains(nameof(RequestUrlEditorViewModel.HasUrlSubstitutions), raised);
        }
        finally
        {
            window.Close();
        }
    }
}
