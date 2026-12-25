using Hermes.App.Services;

namespace Hermes.App.Tests;

/// <summary>The browser is only asked to open web addresses. No window is needed to see a refusal.</summary>
public sealed class DialogServiceOpenUrlTests
{
    [Theory]
    [InlineData("file:///etc/hosts")]
    [InlineData("myapp://authorize?code=1")]
    public async Task Refuses_addresses_that_are_not_web_addresses(string address)
    {
        var dialogs = new DialogService();

        var opened = await dialogs.OpenUrlAsync(new Uri(address));

        Assert.False(opened);
    }
}
