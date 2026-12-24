using System.Text.Json.Serialization;

namespace Hermes.Core.Models;

/// <summary>Per-request settings. For the overrides, <c>null</c> means "use the app-wide default".</summary>
public sealed class RequestSettings
{
    public bool? FollowRedirects { get; set; }
    public bool? VerifySsl { get; set; }
    public int? TimeoutMs { get; set; }

    /// <summary>Responses to this request are not saved, e.g. because they hold credentials.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DontSaveResponses { get; set; }
}
