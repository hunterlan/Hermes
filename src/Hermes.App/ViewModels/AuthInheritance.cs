using Hermes.Core.Models;
using Hermes.Core.Models.Auth;

namespace Hermes.App.ViewModels;

public static class AuthInheritance
{
    /// <summary>The collection and folders above an item, outermost first.</summary>
    public static IReadOnlyList<AuthLevel> OuterLevels(Core.Requests.RequestContext? context)
    {
        if (context?.Collection is not { } collection)
        {
            return [];
        }

        return [new AuthLevel("Collection", collection.Name, collection.Auth), .. context.Folders.Select(folder => new AuthLevel("Folder", folder.Name, folder.Auth))];
    }

    public static string Label(AuthType type) =>
        AuthEditorViewModel.BaseTypes.FirstOrDefault(t => t.Value == type)?.Label ?? type.ToString();

    /// <summary>Levels from the outermost (collection) to <paramref name="self"/>; the nearest level that sets auth is the source.</summary>
    public static List<InheritanceChainNode> Chain(IReadOnlyList<AuthLevel> outerLevels, AuthLevel self)
    {
        var levels = outerLevels.Append(self).ToList();
        var source = levels.FindLastIndex(l => l.Auth.Type != AuthType.Inherit);
        return levels.Select((l, i) =>
        {
            var defines = l.Auth.Type != AuthType.Inherit;
            var status = i == source ? (i == levels.Count - 1 ? "Defined here" : "Source")
                : defines ? "Overridden"
                : "Inherits";
            IReadOnlyList<InheritanceChainDetail> details = defines ? [new InheritanceChainDetail(Label(l.Auth.Type))] : [];
            return new InheritanceChainNode($"{l.Kind} · {l.Name}", status, i == source, i == levels.Count - 1, details);
        }).ToList();
    }

    /// <summary>Items under a container that set their own auth, and how many requests end up using the container's auth.</summary>
    public static AuthUsage Usage(IEnumerable<CollectionNode> items)
    {
        var overrides = new List<AuthOverride>();
        var inheriting = 0;
        var total = 0;
        Walk(items, inherited: true);
        return new AuthUsage(overrides, inheriting, total);

        void Walk(IEnumerable<CollectionNode> nodes, bool inherited)
        {
            foreach (var node in nodes)
            {
                switch (node)
                {
                    case HttpRequestModel request:
                        total++;
                        if (request.Auth.Type != AuthType.Inherit)
                        {
                            overrides.Add(new AuthOverride(request.Method, request.Name, Label(request.Auth.Type)));
                        }
                        else if (inherited)
                        {
                            inheriting++;
                        }

                        break;
                    case FolderModel folder:
                        if (folder.Auth.Type != AuthType.Inherit)
                        {
                            overrides.Add(new AuthOverride(null, folder.Name, Label(folder.Auth.Type)));
                        }

                        Walk(folder.Items, inherited && folder.Auth.Type == AuthType.Inherit);
                        break;
                }
            }
        }
    }
}
