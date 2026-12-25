using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Hermes.App.Controls;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.App.Views;
using Hermes.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

/// <summary>
/// What the Headers sections of a request and of a container do when working out their rows goes wrong: a bug is
/// shown in the section, half-typed input is not one, and a container that is gone is no exception at all.
/// </summary>
public class PreviewFailureTests
{
    private const string HeadersName = "HeadersPreviewFailure";

    private static WorkspaceService Workspace => App.Services.GetRequiredService<WorkspaceService>();

    private sealed record Setup(CollectionModel Collection, FolderModel Folder, HttpRequestModel Request);

    /// <summary>Collection (X-Tenant) &gt; folder "Users" (X-Trace) &gt; a request.</summary>
    private static async Task<Setup> CreateSetupAsync()
    {
        var collection = await Workspace.CreateCollectionAsync("Preview " + Guid.NewGuid());
        collection.Headers = [new KeyValueItem("X-Tenant", "shop")];
        collection.Variables.Add(new Variable { Key = "baseUrl", Value = "https://api.example.com" });
        var folder = new FolderModel { Name = "Users", Headers = [new KeyValueItem("X-Trace", "folder")] };
        await Workspace.AddNodeAsync(collection, null, folder);
        var request = new HttpRequestModel { Name = "List", Url = "{{baseUrl}}/users" };
        await Workspace.AddNodeAsync(collection, folder, request);
        return new Setup(collection, folder, request);
    }

    /// <summary>
    /// A collection file edited by hand can say <c>"headers": null</c>. Nothing in the app writes that, and the
    /// preview can't know what to show for it, so it is the one real input that makes the preview throw.
    /// </summary>
    private static void BreakHeaders(CollectionModel collection) => collection.Headers = null!;

    private static void BreakHeaders(FolderModel folder) => folder.Headers = null!;

    private static async Task<RequestTabViewModel> OpenRequestAsync(MainWindowViewModel vm, HttpRequestModel request)
    {
        await vm.TabHost.OpenRequestAsync(request);
        UiTestHelpers.Pump();
        return Assert.IsType<RequestTabViewModel>(vm.Tabs.ActiveTab);
    }

    private static void SelectHeadersTab(Window window)
    {
        UiTestHelpers.Pump();
        var tabs = window.GetVisualDescendants().OfType<TabControl>()
            .First(t => t.IsEffectivelyVisible && t.Items.OfType<TabItem>().Any(i => i.Header is string s && s.StartsWith("Headers")));
        tabs.SelectedItem = tabs.Items.OfType<TabItem>().First(i => i.Header is string s && s.StartsWith("Headers"));
        UiTestHelpers.Pump();
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    [AvaloniaFact]
    public async Task A_bug_in_the_request_preview_is_shown_in_the_headers_section_with_details_to_copy()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var setup = await CreateSetupAsync();
        try
        {
            var tab = await OpenRequestAsync(vm, setup.Request);
            Assert.False(tab.HeadersEditor.HasFailure);
            tab.Sections.HeadersExpanded = true;

            BreakHeaders(setup.Collection);
            tab.Preview.Refresh();
            UiTestHelpers.Pump();

            var failure = Assert.IsType<RequestFailureViewModel>(tab.HeadersEditor.Failure);
            Assert.Equal("Couldn't work out this section", failure.Headline);
            Assert.Contains("Value cannot be null", failure.OriginalMessage);
            Assert.Equal("preview failed", tab.HeadersEditor.Summary);
            Assert.False(tab.HeadersEditor.HasInheritedRows);
            Assert.False(tab.HeadersEditor.HasAutomaticRows);
            Assert.Equal("{{baseUrl}}/users", tab.Preview.ResolvedUrl);

            var view = Find<PreviewFailureView>(window.GetVisualDescendants().OfType<RequestTabView>().Single(v => v.IsEffectivelyVisible), HeadersName);
            Assert.True(view.IsEffectivelyVisible);
            Assert.Equal("Couldn't work out this section", Find<SelectableTextBlock>(view, "PreviewFailureHeadlineText").Text);
            Assert.False(Find<CollapsibleSection>(view, "PreviewFailureDetailsSection").IsExpanded);
            failure.IsDetailsExpanded = true;
            UiTestHelpers.Pump();
            Find<Button>(view, "CopyPreviewFailureDetailsButton").Command!.Execute(null);
            Assert.Contains("Value cannot be null", await window.Clipboard!.TryGetTextAsync());

            // The next preview that works takes the notice away again.
            setup.Collection.Headers = [new KeyValueItem("X-Tenant", "shop")];
            tab.Preview.Refresh();
            UiTestHelpers.Pump();
            Assert.False(tab.HeadersEditor.HasFailure);
            Assert.False(view.IsEffectivelyVisible);
            Assert.True(tab.HeadersEditor.HasInheritedRows);
            Assert.Equal("2 inherited · 5 added automatically", tab.HeadersEditor.Summary);
        }
        finally
        {
            await Workspace.DeleteCollectionAsync(setup.Collection);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_bug_found_when_an_inherited_header_is_skipped_is_shown_too_and_the_edit_still_counts()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var setup = await CreateSetupAsync();
        try
        {
            var tab = await OpenRequestAsync(vm, setup.Request);
            var row = tab.HeadersEditor.InheritedRows.Single(header => header.Key == "X-Tenant");
            var changes = 0;
            tab.HeadersEditor.Changed += () => changes++;

            BreakHeaders(setup.Collection);
            row.IsSent = false;

            Assert.True(tab.HeadersEditor.HasFailure);
            Assert.Equal(1, changes);
            Assert.Equal(["X-Tenant"], tab.HeadersEditor.SkippedInheritedHeaders);
        }
        finally
        {
            await Workspace.DeleteCollectionAsync(setup.Collection);
            window.Close();
        }
    }

    /// <summary>Typing a URL or a variable passes through all of these. None is a bug, so none shows a notice.</summary>
    [AvaloniaTheory]
    [InlineData("{{", "http://{{")]
    [InlineData("{{base", "http://{{base")]
    [InlineData("{{baseUrl}}/users/{{", "https://api.example.com/users/{{")]
    [InlineData("{{missing}}/users", "http://{{missing}}/users")]
    [InlineData("{{$guid", "http://{{$guid")]
    [InlineData("https://", "https://")]
    [InlineData("http://[::1", "http://[::1")]
    [InlineData("{{baseUrl}}/users/:id/", "https://api.example.com/users//")]
    [InlineData("", "")]
    public async Task Half_typed_urls_and_variables_are_no_failure_and_resolve_as_before(string typed, string expectedSendsTo)
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var setup = await CreateSetupAsync();
        try
        {
            var tab = await OpenRequestAsync(vm, setup.Request);

            tab.UrlEditor.Url = typed;
            tab.Preview.Refresh();

            Assert.False(tab.HeadersEditor.HasFailure);
            Assert.Equal(expectedSendsTo, tab.Preview.ResolvedUrl);
            Assert.True(tab.HeadersEditor.HasInheritedRows);
            Assert.True(tab.HeadersEditor.HasAutomaticRows);
        }
        finally
        {
            await Workspace.DeleteCollectionAsync(setup.Collection);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task A_container_that_is_gone_clears_the_rows_without_an_exception_or_a_notice()
    {
        var setup = await CreateSetupAsync();
        using var temp = new TempWorkspace();
        var headers = new ContainerHeadersViewModel(RequestTabTestServices.Create(temp), new NullTabHost(), Guid.NewGuid(), isFolder: true);
        headers.Headers.Load([new KeyValueItem("X-Own", "1")]);
        var thrown = new List<Exception>();
        var thread = Environment.CurrentManagedThreadId;
        void Record(object? _, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            if (Environment.CurrentManagedThreadId == thread)
            {
                thrown.Add(e.Exception);
            }
        }

        AppDomain.CurrentDomain.FirstChanceException += Record;
        try
        {
            headers.Refresh();
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Record;
            await Workspace.DeleteCollectionAsync(setup.Collection);
        }

        Assert.Empty(thrown);
        Assert.False(headers.HasFailure);
        Assert.Empty(headers.InheritedRows);
        Assert.Empty(headers.Chain);
        Assert.Equal("", headers.UsageText);
        Assert.Equal("Headers (1)", headers.TabTitle);
    }

    [AvaloniaFact]
    public async Task A_bug_in_the_headers_of_a_folder_is_shown_in_its_tab_and_does_not_close_the_app()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var setup = await CreateSetupAsync();
        try
        {
            await vm.TabHost.OpenFolderAsync(setup.Folder);
            var tab = Assert.IsType<FolderTabViewModel>(vm.Tabs.ActiveTab);
            Assert.False(tab.HeadersEditor.HasFailure);
            Assert.Single(tab.HeadersEditor.InheritedRows);

            BreakHeaders(setup.Collection);
            tab.OnWorkspaceChanged();
            SelectHeadersTab(window);

            var failure = Assert.IsType<RequestFailureViewModel>(tab.HeadersEditor.Failure);
            Assert.Equal("Couldn't work out this section", failure.Headline);
            Assert.Contains("Value cannot be null", failure.OriginalMessage);
            Assert.Empty(tab.HeadersEditor.InheritedRows);
            Assert.Empty(tab.HeadersEditor.Chain);

            var section = window.GetVisualDescendants().OfType<ContainerHeadersSection>().Single(view => view.IsEffectivelyVisible);
            Assert.True(Find<PreviewFailureView>(section, HeadersName).IsEffectivelyVisible);

            setup.Collection.Headers = [new KeyValueItem("X-Tenant", "shop")];
            tab.OnWorkspaceChanged();
            Assert.False(tab.HeadersEditor.HasFailure);
            Assert.Single(tab.HeadersEditor.InheritedRows);
        }
        finally
        {
            await Workspace.DeleteCollectionAsync(setup.Collection);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_failure_view_is_hidden_without_a_failure()
    {
        var view = new PreviewFailureView();
        var window = new Window { Content = view, Width = 600, Height = 400 };
        window.Show();
        UiTestHelpers.Pump();

        Assert.False(view.IsEffectivelyVisible);
        window.Close();
    }
}
