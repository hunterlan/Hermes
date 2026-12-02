namespace Hermes.App.ViewModels;

/// <summary>The notes shown after a key-value row: its tag, and a warning tag when the tag is a warning.</summary>
public sealed record RowTag(string Tag, string Warning);
