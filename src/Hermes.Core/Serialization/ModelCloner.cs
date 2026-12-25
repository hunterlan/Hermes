using System.Text.Json;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;

namespace Hermes.Core.Serialization;

/// <summary>Deep copies and structural comparison via the JSON representation.</summary>
public static class ModelCloner
{
    public static HttpRequestModel Clone(HttpRequestModel model) =>
        JsonSerializer.Deserialize(Serialize(model), HermesJson.HttpRequestModel)!;

    public static FolderModel Clone(FolderModel model) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(model, HermesJson.FolderModel),
            HermesJson.FolderModel)!;

    public static CollectionModel Clone(CollectionModel model) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(model, HermesJson.CollectionModel),
            HermesJson.CollectionModel)!;

    public static EnvironmentModel Clone(EnvironmentModel model) =>
        JsonSerializer.Deserialize(Serialize(model), HermesJson.EnvironmentModel)!;

    public static SessionState Clone(SessionState session) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(session, HermesJson.SessionState),
            HermesJson.SessionState)!;

    public static AuthConfig Clone(AuthConfig model) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(model, HermesJson.AuthConfig),
            HermesJson.AuthConfig)!;

    public static string Serialize(HttpRequestModel model) =>
        JsonSerializer.Serialize(model, HermesJson.HttpRequestModel);

    /// <summary>
    /// What the request contains, for telling whether it was edited: a yes to uploading an imported file is not an
    /// edit, so it is left out.
    /// </summary>
    public static string SerializeContent(HttpRequestModel model)
    {
        if (!model.Body.HasConfirmations())
        {
            return Serialize(model);
        }

        var copy = Clone(model);
        copy.Body.ForgetConfirmations();
        return Serialize(copy);
    }

    public static string Serialize(EnvironmentModel model) =>
        JsonSerializer.Serialize(model, HermesJson.EnvironmentModel);

    /// <summary>Recursively clones a node, giving it and all descendants fresh ids (used by "Duplicate").</summary>
    public static CollectionNode Duplicate(CollectionNode node)
    {
        var json = JsonSerializer.Serialize(node, HermesJson.CollectionNode);
        var copy = JsonSerializer.Deserialize(json, HermesJson.CollectionNode)!;
        Reassign(copy);
        return copy;

        static void Reassign(CollectionNode n)
        {
            n.Id = Guid.NewGuid();
            if (n is FolderModel f)
            {
                foreach (var child in f.Items)
                {
                    Reassign(child);
                }
            }
        }
    }
}
