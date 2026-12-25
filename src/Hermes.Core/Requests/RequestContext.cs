using Hermes.Core.Models;

namespace Hermes.Core.Requests;

/// <summary>
/// Everything outside the request itself that affects how it is sent. <see cref="RequestContextResolver"/> works out what
/// it adds to a request.
/// </summary>
public sealed class RequestContext
{
    public CollectionModel? Collection { get; init; }

    /// <summary>Ancestor folders of the request, outermost first.</summary>
    public IReadOnlyList<FolderModel> Folders { get; init; } = [];

    public EnvironmentModel? Environment { get; init; }
    public EnvironmentModel? Globals { get; init; }
    public AppSettings Settings { get; init; } = new();

    public static RequestContext Empty { get; } = new();
}
