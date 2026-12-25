using Hermes.Core.Web;

namespace Hermes.Core.Tests;

public sealed class WebAddressTests
{
    [Theory]
    [InlineData("http://auth.test/authorize")]
    [InlineData("https://auth.test/authorize")]
    public void Http_and_https_are_web_addresses(string address) =>
        Assert.True(WebAddress.IsWeb(new Uri(address)));

    [Theory]
    [InlineData("file:///etc/hosts")]
    [InlineData("myapp://authorize?code=1")]
    [InlineData("ftp://files.test/readme")]
    public void Other_schemes_are_not_web_addresses(string address) =>
        Assert.False(WebAddress.IsWeb(new Uri(address)));
}
