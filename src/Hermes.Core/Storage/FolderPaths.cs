namespace Hermes.Core.Storage;

/// <summary>Compares folder paths the way the operating system does.</summary>
public static class FolderPaths
{
    /// <summary>
    /// True when both full paths name the same folder. A separator at the end doesn't matter; upper and lower case
    /// only matter on Linux.
    /// </summary>
    public static bool AreSame(string first, string second, HostPlatform platform) =>
        string.Equals(Path.TrimEndingDirectorySeparator(first), Path.TrimEndingDirectorySeparator(second),
            platform == HostPlatform.Linux ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
