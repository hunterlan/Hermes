using Hermes.Core;
using Hermes.Core.Storage;

namespace Hermes.App.Views.Dialogs;

/// <summary>The buttons offered when the data folder can't be used at startup.</summary>
public static class StartupFolderChoices
{
    public const string UseDefaultFolder = "default-folder";
    public const string ChooseFolder = "choose-folder";

    /// <summary>
    /// "Use default folder" (only when <paramref name="failedFolder"/> isn't the default folder already, or it would
    /// fail the same way again) and "Choose another folder".
    /// </summary>
    public static IReadOnlyList<StorageDialogChoice> For(string failedFolder, HostPlatform platform)
    {
        var choices = new List<StorageDialogChoice>();
        if (!FolderPaths.AreSame(Path.GetFullPath(failedFolder), Path.GetFullPath(AppPaths.DefaultDataDirectory), platform))
        {
            choices.Add(new StorageDialogChoice("Use default folder", UseDefaultFolder));
        }

        choices.Add(new StorageDialogChoice("Choose another folder", ChooseFolder, "accent", PicksFolder: true));
        return choices;
    }
}
