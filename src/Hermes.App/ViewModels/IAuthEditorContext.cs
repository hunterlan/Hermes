using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Variables;

namespace Hermes.App.ViewModels;

/// <summary>
/// What the auth editor of a tab needs from that tab: the variables in effect, the SSL setting, the auth it inherits,
/// the levels above it and the items it supplies auth to. Asked for when needed, so it is always current.
/// </summary>
public interface IAuthEditorContext
{
    /// <summary>The variables in effect, for resolving OAuth fields when fetching a token.</summary>
    VariableScope BuildScope();

    /// <summary>Whether token requests verify SSL certificates: the setting in effect where the auth is edited.</summary>
    bool VerifySsl { get; }

    /// <summary>Where <see cref="VerifySsl"/> comes from: the request's own override, or the app-wide setting.</summary>
    SslSettingSource SslSource { get; }

    /// <summary>The auth that "inherit" resolves to, for the explanatory text; null where there is nothing above (a collection).</summary>
    EffectiveAuth? ResolveInheritedAuth();

    /// <summary>The levels above the edited item (outermost first) plus its own kind and name, for "where does auth come from".</summary>
    AuthChainSource ChainSource();

    /// <summary>For collections and folders: the items whose auth this one supplies; null for a request.</summary>
    IEnumerable<CollectionNode>? ContainedItems();
}
