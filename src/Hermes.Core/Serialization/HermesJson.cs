using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;

namespace Hermes.Core.Serialization;

/// <summary>
/// The only way into the JSON of Hermes's own files. Every read and write goes through these type infos, so the
/// rules of <see cref="NullTolerantContract"/> apply to all of them and a new place can't forget them: the
/// generated <see cref="HermesJsonContext"/> underneath is not visible outside Core.
/// </summary>
public static class HermesJson
{
    private static readonly JsonSerializerOptions Options = new(HermesJsonContext.Default.Options)
    {
        TypeInfoResolver = HermesJsonContext.Default.WithAddedModifier(NullTolerantContract.Apply),
    };

    public static JsonTypeInfo<CollectionModel> CollectionModel { get; } = InfoFor<CollectionModel>();
    public static JsonTypeInfo<EnvironmentModel> EnvironmentModel { get; } = InfoFor<EnvironmentModel>();
    public static JsonTypeInfo<HttpRequestModel> HttpRequestModel { get; } = InfoFor<HttpRequestModel>();
    public static JsonTypeInfo<FolderModel> FolderModel { get; } = InfoFor<FolderModel>();
    public static JsonTypeInfo<CollectionNode> CollectionNode { get; } = InfoFor<CollectionNode>();
    public static JsonTypeInfo<AuthConfig> AuthConfig { get; } = InfoFor<AuthConfig>();
    public static JsonTypeInfo<List<Variable>> VariableList { get; } = InfoFor<List<Variable>>();
    public static JsonTypeInfo<HistoryEntry> HistoryEntry { get; } = InfoFor<HistoryEntry>();
    public static JsonTypeInfo<AppSettings> AppSettings { get; } = InfoFor<AppSettings>();
    public static JsonTypeInfo<SessionState> SessionState { get; } = InfoFor<SessionState>();
    public static JsonTypeInfo<SavedResponse> SavedResponse { get; } = InfoFor<SavedResponse>();
    public static JsonTypeInfo<WorkspaceInfo> WorkspaceInfo { get; } = InfoFor<WorkspaceInfo>();
    public static JsonTypeInfo<Dictionary<string, Dictionary<string, string>>> SecretsByOwner { get; } =
        InfoFor<Dictionary<string, Dictionary<string, string>>>();

    /// <summary>The type info of any type the context knows, for code that works on a type it only has at run time.</summary>
    public static JsonTypeInfo InfoOf(Type type) => Options.GetTypeInfo(type);

    private static JsonTypeInfo<T> InfoFor<T>() => (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));
}
