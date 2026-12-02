namespace Hermes.App.ViewModels;

/// <summary>The levels above an edited item (outermost first), plus the item's own kind and name.</summary>
public sealed record AuthChainSource(IReadOnlyList<AuthLevel> OuterLevels, string Kind, string Name);
