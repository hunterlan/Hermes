using System.Text.Json;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;

namespace Hermes.Core.Serialization;

/// <summary>Deep copies and structural comparison via the JSON representation.</summary>
public static class ModelCloner
{
    public static HttpRequestModel Clone(HttpRequestModel model) =>
        JsonSerializer.Deserialize(Serialize(model), HermesJsonContext.Default.HttpRequestModel)!;

    public static FolderModel Clone(FolderModel model) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(model, HermesJsonContext.Default.FolderModel),
            HermesJsonContext.Default.FolderModel)!;

    public static CollectionModel Clone(CollectionModel model) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(model, HermesJsonContext.Default.CollectionModel),
            HermesJsonContext.Default.CollectionModel)!;

    public static EnvironmentModel Clone(EnvironmentModel model) =>
        JsonSerializer.Deserialize(Serialize(model), HermesJsonContext.Default.EnvironmentModel)!;

    public static SessionState Clone(SessionState session) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(session, HermesJsonContext.Default.SessionState),
            HermesJsonContext.Default.SessionState)!;

    public static AuthConfig Clone(AuthConfig model) =>
        JsonSerializer.Deserialize(JsonSerializer.Serialize(model, HermesJsonContext.Default.AuthConfig),
            HermesJsonContext.Default.AuthConfig)!;

    public static string Serialize(HttpRequestModel model) =>
        JsonSerializer.Serialize(model, HermesJsonContext.Default.HttpRequestModel);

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
        JsonSerializer.Serialize(model, HermesJsonContext.Default.EnvironmentModel);

    /// <summary>Recursively clones a node, giving it and all descendants fresh ids (used by "Duplicate").</summary>
    public static CollectionNode Duplicate(CollectionNode node)
    {
        var json = JsonSerializer.Serialize(node, HermesJsonContext.Default.CollectionNode);
        var copy = JsonSerializer.Deserialize(json, HermesJsonContext.Default.CollectionNode)!;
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
