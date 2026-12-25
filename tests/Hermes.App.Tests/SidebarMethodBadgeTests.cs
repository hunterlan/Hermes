using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Hermes.App.Controls;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.App.ViewModels.Sidebar;
using Hermes.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

/// <summary>The method badge in the collections sidebar shows each request's own method, with no converter in between.</summary>
public class SidebarMethodBadgeTests
{
    private const string RequestMethod = "PATCH";

    private static WorkspaceService Workspace => App.Services.GetRequiredService<WorkspaceService>();

    [AvaloniaFact]
    public async Task Each_request_row_shows_its_own_method_and_folders_show_none()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var collection = await Workspace.CreateCollectionAsync("Badge " + Guid.NewGuid());
        var folder = new FolderModel { Name = "Folder " + Guid.NewGuid() };
        await Workspace.AddNodeAsync(collection, null, folder);
        await Workspace.AddNodeAsync(collection, null, new HttpRequestModel { Name = "Patch it", Method = RequestMethod });
        try
        {
            vm.SelectedPane = SidebarPane.Collections;
            UiTestHelpers.Pump();
            var root = Assert.IsType<CollectionNodeViewModel>(vm.Collections.Find(collection.Id));
            var request = root.Children.OfType<RequestNodeViewModel>().Single();
            var folderNode = root.Children.OfType<FolderNodeViewModel>().Single();
            root.IsExpanded = true;
            folderNode.IsExpanded = true;
            UiTestHelpers.Pump();

            Assert.Equal(RequestMethod, request.Method);
            Assert.Null(folderNode.Method);
            Assert.Equal(RequestMethod, BadgeFor(window, request).Method);
            Assert.Null(BadgeFor(window, folderNode).Method);
        }
        finally
        {
            await Workspace.DeleteCollectionAsync(collection);
            window.Close();
        }
    }

    private static MethodBadge BadgeFor(Avalonia.Controls.Window window, TreeNodeViewModel node) =>
        window.GetVisualDescendants().OfType<MethodBadge>().Single(badge => ReferenceEquals(badge.DataContext, node));
}
