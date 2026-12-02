namespace Hermes.App.ViewModels;

/// <summary>A size in bytes as the response pane shows it: B, KB or MB.</summary>
public static class ByteSizeText
{
    public const long BytesPerKilobyte = 1024;
    public const long BytesPerMegabyte = BytesPerKilobyte * 1024;

    public static string Format(long bytes) => bytes switch
    {
        < BytesPerKilobyte => $"{bytes} B",
        < BytesPerMegabyte => $"{(double)bytes / BytesPerKilobyte:0.##} KB",
        _ => $"{(double)bytes / BytesPerMegabyte:0.##} MB",
    };
}
