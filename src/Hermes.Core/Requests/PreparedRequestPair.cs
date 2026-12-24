using Hermes.Core.Http;

namespace Hermes.Core.Requests;

/// <summary>A request ready to send and its copy with secrets masked, as returned by <see cref="RequestPreparer.PrepareWithMasked"/>.</summary>
public sealed record PreparedRequestPair(PreparedRequest Request, PreparedRequest Masked)
{
    /// <summary>The secrets that went into the request, to mask in what comes back before it is saved.</summary>
    public required IReadOnlyList<string> SecretValues { get; init; }
}
