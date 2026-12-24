namespace Hermes.Core.Models;

/// <summary>How much of a response body is read into memory: the range the setting accepts, and its value in bytes.</summary>
public static class ResponseSizeLimit
{
    public const int DefaultMb = 100;
    public const int MinMb = 1;

    /// <summary>A body is also shown as text, and a .NET string can't hold more than about 1023 MB of characters.</summary>
    public const int MaxMb = 1000;

    private const long BytesPerMegabyte = 1024 * 1024;

    /// <summary>The limit in bytes. A hand-edited setting outside the range counts as the nearest value in it.</summary>
    public static long ToBytes(int megabytes) => Math.Clamp(megabytes, MinMb, MaxMb) * BytesPerMegabyte;
}
