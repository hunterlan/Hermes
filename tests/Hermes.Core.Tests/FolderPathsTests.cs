using Hermes.Core.Storage;

namespace Hermes.Core.Tests;

public class FolderPathsTests
{
    [Theory]
    [InlineData(HostPlatform.Linux, false)]
    [InlineData(HostPlatform.MacOS, true)]
    [InlineData(HostPlatform.Windows, true)]
    [InlineData(HostPlatform.Other, true)]
    public void Case_only_matters_on_linux(HostPlatform platform, bool same) =>
        Assert.Equal(same, FolderPaths.AreSame("/data/Hermes", "/data/hermes", platform));

    [Theory]
    [InlineData(HostPlatform.Linux)]
    [InlineData(HostPlatform.Windows)]
    public void A_separator_at_the_end_does_not_matter(HostPlatform platform)
    {
        Assert.True(FolderPaths.AreSame("/data/hermes" + Path.DirectorySeparatorChar, "/data/hermes", platform));
        Assert.False(FolderPaths.AreSame("/data/hermes", "/data/other", platform));
    }
}
