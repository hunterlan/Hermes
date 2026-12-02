using Hermes.App.ViewModels;
using Hermes.Core.Auth;
using Hermes.Core.Models;
using Hermes.Core.Variables;

namespace Hermes.App.Tests;

/// <summary>
/// A tab's side of the auth editor for tests, with the values a standalone request would have: no variables, the
/// app-wide SSL setting, nothing inherited and nothing contained.
/// </summary>
internal sealed class TestAuthEditorContext : IAuthEditorContext
{
    public VariableScope Scope { get; set; } = VariableScope.Empty;
    public bool VerifySsl { get; set; } = true;
    public SslSettingSource SslSource { get; set; } = SslSettingSource.AppWide;
    public EffectiveAuth? InheritedAuth { get; set; }
    public IEnumerable<CollectionNode>? Contained { get; set; }

    VariableScope IAuthEditorContext.BuildScope() => Scope;

    bool IAuthEditorContext.VerifySsl => VerifySsl;

    SslSettingSource IAuthEditorContext.SslSource => SslSource;

    EffectiveAuth? IAuthEditorContext.ResolveInheritedAuth() => InheritedAuth;

    AuthChainSource IAuthEditorContext.ChainSource() => new([], "Request", "Test");

    IEnumerable<CollectionNode>? IAuthEditorContext.ContainedItems() => Contained;
}
