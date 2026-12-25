using Hermes.Core.Http;
using Hermes.Core.Models;

namespace Hermes.Core.Requests;

/// <summary>
/// Describes a bug found while working out what a request's or container's Headers section shows. Half-typed input
/// never gets here: the preview handles it without an exception, so what arrives is for a bug report.
/// </summary>
public static class PreviewFailureDescriber
{
    public const string Headline = "Couldn't work out this section";

    public static RequestFailure FromUnexpected(Exception exception) => new()
    {
        Kind = RequestFailureKind.UnexpectedPreviewFailure,
        Headline = Headline,
        Facts = "Something unexpected went wrong, so part of what is shown here is left out. Copy the details if you report this.",
        Details = [new FailureDetail("Error", NetworkFailureClassifier.DescribeChain(exception))],
        OriginalMessage = ExceptionText.Flatten(exception),
    };
}
