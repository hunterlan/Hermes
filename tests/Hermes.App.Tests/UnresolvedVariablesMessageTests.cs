using Hermes.App.ViewModels;
using Hermes.Core.Models;
using Hermes.Core.Requests;

namespace Hermes.App.Tests;

public class UnresolvedVariablesMessageTests
{
    [Theory]
    [InlineData("missing", "{{missing}} has no value in Staging, so the literal text would be sent.")]
    [InlineData("missing,other", "{{missing}}, {{other}} have no value in Staging, so the literal text would be sent.")]
    [InlineData("empty1", "{{empty1}} is empty in Staging, so nothing would be sent in its place.")]
    [InlineData("empty1,empty2", "{{empty1}}, {{empty2}} are empty in Staging, so nothing would be sent in their place.")]
    [InlineData("empty1,missing", "{{missing}} has no value in Staging, so the literal text would be sent.\n\n{{empty1}} is empty in Staging, so nothing would be sent in its place.")]
    [InlineData("loop", "{{loop}} has no value in Staging, so the literal text would be sent.")]
    public void It_says_what_would_be_sent(string names, string expected)
    {
        var context = new RequestContext
        {
            Environment = new EnvironmentModel
            {
                Name = "Staging",
                Variables = [new Variable("empty1", ""), new Variable("empty2", ""), new Variable("loop", "{{loop}}")],
            },
        };

        Assert.Equal(expected, UnresolvedVariablesMessage.Create(names.Split(','), RequestContextResolver.BuildScope(context), "Staging"));
    }

    [Fact]
    public void Without_an_environment_it_says_so()
    {
        Assert.Equal("{{missing}} has no value with no environment selected, so the literal text would be sent.",
            UnresolvedVariablesMessage.Create(["missing"], RequestContextResolver.BuildScope(RequestContext.Empty), null));
    }
}
