namespace Hermes.TestSupport;

/// <summary>A request as <see cref="RecordingHttpServer"/> received it.</summary>
/// <param name="HeaderLines">The header lines as they came, "Name: value", in order.</param>
public sealed record RecordedRequest(string Method, string Target, IReadOnlyList<string> HeaderLines, string Body)
{
    public string? Header(string name) => HeaderLines
        .Where(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
        .Select(line => line[(name.Length + 1)..].Trim())
        .FirstOrDefault();
}
