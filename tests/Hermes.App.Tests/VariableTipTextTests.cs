using Hermes.App.Controls;
using Hermes.Core.Variables;

namespace Hermes.App.Tests;

public class VariableTipTextTests
{
    [Fact]
    public void A_defined_variable_shows_its_value_and_an_empty_one_says_so()
    {
        var scope = new VariableScopeBuilder().Set("host", "api.test").Set("blank", "").Build();

        Assert.Equal("host\napi.test", VariableTipText.For("host", scope));
        Assert.Equal("blank\n(empty)", VariableTipText.For("blank", scope));
    }

    [Fact]
    public void An_unknown_variable_says_where_to_define_it()
    {
        Assert.Equal(
            "nope\nUnresolved variable. Define it in an environment, globals or collection variables.",
            VariableTipText.For("nope", VariableScope.Empty));
    }
}
