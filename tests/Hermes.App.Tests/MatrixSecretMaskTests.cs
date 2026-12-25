using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Hermes.App.Services;
using Hermes.App.ViewModels;
using Hermes.Core.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Hermes.App.Tests;

/// <summary>The matrix masks secret cells; the cells that are not secret must still work like plain text.</summary>
public class MatrixSecretMaskTests
{
    private const string PlainValue = "https://example.test/plain";
    private const string SecretValue = "hunter2-secret";

    private static WorkspaceService Workspace => App.Services.GetRequiredService<WorkspaceService>();

    [AvaloniaFact]
    public async Task Matrix_masks_secret_cells_and_plain_cells_stay_readable_copy_and_cut()
    {
        var (window, vm) = UiTestHelpers.ShowMainWindow();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var plainKey = "maskPlain" + suffix;
        var secretKey = "maskSecret" + suffix;
        var environment = await Workspace.CreateEnvironmentAsync("Mask " + Guid.NewGuid());
        environment.Variables.Add(new Variable(plainKey, PlainValue));
        environment.Variables.Add(new Variable(secretKey, SecretValue) { Type = VariableType.Secret });
        await Workspace.SaveEnvironmentAsync(environment);

        try
        {
            vm.TabHost.OpenEnvironmentMatrixCommand.Execute(null);
            var matrix = Assert.IsType<EnvironmentMatrixTabViewModel>(vm.Tabs.ActiveTab);
            UiTestHelpers.Pump();
            var plainCell = Assert.Single(matrix.Rows, r => r.Name == plainKey).Cells.Single(c => c.Column.Model == environment);
            var secretCell = Assert.Single(matrix.Rows, r => r.Name == secretKey).Cells.Single(c => c.Column.Model == environment);
            var plainBox = BoxFor(window, plainCell);
            var secretBox = BoxFor(window, secretCell);

            Assert.True(IsMasked(secretBox));
            Assert.False(IsMasked(plainBox));

            var clipboard = window.Clipboard!;
            plainBox.Focus();
            plainBox.SelectAll();
            Assert.True(plainBox.CanCopy);
            plainBox.Copy();
            Assert.Equal(PlainValue, await clipboard.TryGetTextAsync());

            await clipboard.ClearAsync();
            Assert.True(plainBox.CanCut);
            plainBox.Cut();
            Assert.Equal(PlainValue, await clipboard.TryGetTextAsync());
            Assert.Equal("", plainBox.Text);

            secretBox.Focus();
            UiTestHelpers.Pump();
            secretBox.SelectAll();
            Assert.False(secretBox.CanCopy);

            // Avalonia hides a revealed mask when the box loses focus, so a plain cell must not have one at all.
            Assert.False(plainBox.IsFocused);
            Assert.False(IsMasked(plainBox));
        }
        finally
        {
            await Workspace.DeleteEnvironmentAsync(environment);
            window.Close();
        }
    }

    private static bool IsMasked(TextBox box) => box.PasswordChar != default && !box.RevealPassword;

    private static TextBox BoxFor(Window window, MatrixCell cell) =>
        window.GetVisualDescendants().OfType<TextBox>().Single(box => ReferenceEquals(box.DataContext, cell));
}
