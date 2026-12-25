namespace Hermes.Core.Problems;

/// <summary>
/// A problem in words the user can act on: what happened (<see cref="Summary"/>), what to do about it
/// (<see cref="NextStep"/>) and the raw technical text (<see cref="Details"/>), which is shown only on request.
/// Use <see cref="Plain"/> when no exception is involved. Storage problems are the subtype
/// <see cref="Hermes.Core.Storage.StorageError"/>.
/// </summary>
/// <param name="Summary">One plain sentence, with no exception type names or positions in bytes.</param>
/// <param name="NextStep">One plain sentence telling what to do, or null when there is nothing to suggest.</param>
/// <param name="Details">The raw message, exception type and location, for Details and Copy details.</param>
/// <param name="Location">The file or folder concerned; the Reveal action works on it. Null when there isn't one.</param>
public record ProblemReport(string Summary, string? NextStep, string Details, string? Location = null)
{
    /// <summary>The summary followed by the next step, as one text.</summary>
    public string Message => NextStep is null ? Summary : $"{Summary} {NextStep}";

    /// <summary>A problem that isn't about one exception, such as a refusal Hermes detected itself.</summary>
    public static ProblemReport Plain(string summary, string? nextStep = null, string? details = null, string? location = null) =>
        new(summary, nextStep, details ?? summary, location);
}
