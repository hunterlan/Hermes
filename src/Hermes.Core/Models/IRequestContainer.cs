using Hermes.Core.Models.Auth;

namespace Hermes.Core.Models;

/// <summary>A collection or a folder: it holds requests and supplies them with auth and headers.</summary>
public interface IRequestContainer
{
    string Name { get; set; }

    string? Description { get; set; }

    AuthConfig Auth { get; set; }

    List<KeyValueItem> Headers { get; set; }
}
