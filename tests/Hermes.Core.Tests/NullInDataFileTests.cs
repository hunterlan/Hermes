using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Hermes.Core.Models;
using Hermes.Core.Requests;
using Hermes.Core.Secrets;
using Hermes.Core.Serialization;
using Hermes.Core.Storage;

namespace Hermes.Core.Tests;

/// <summary>
/// A hand-edited data file with <c>null</c> where Hermes keeps a list or a group of settings must load like one with
/// the field missing. The walk goes over every property of every saved model by reflection, so a property added
/// later is checked without anyone remembering to list it.
/// </summary>
public class NullInDataFileTests : IDisposable
{
    private static readonly Type[] SavedRoots =
    [
        typeof(CollectionModel), typeof(EnvironmentModel), typeof(SessionState), typeof(HistoryEntry),
        typeof(SavedResponse), typeof(AppSettings), typeof(WorkspaceInfo),
    ];

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void A_null_for_a_list_or_group_loads_as_the_default_in_every_saved_model()
    {
        var failures = new List<string>();
        var checkedFields = 0;
        foreach (var root in SavedRoots)
        {
            var info = HermesJson.InfoOf(root);
            var json = JsonNode.Parse(JsonSerializer.Serialize(ModelPopulator.Create(root), info))!;
            foreach (var target in NullFieldWalker.NeverNullFields(root, json, []))
            {
                checkedFields++;
                foreach (var variant in target.Variants)
                {
                    var text = NullFieldWalker.Break(JsonNode.Parse(json.ToJsonString())!, target.Steps, variant).ToJsonString();
                    try
                    {
                        var loaded = JsonSerializer.Deserialize(text, info)!;
                        failures.AddRange(NullFieldWalker.NullsLeftIn(loaded, root.Name).Select(n => $"{target.Path} {variant}: {n}"));
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{target.Path} {variant}: {ex.GetType().Name} {ex.Message}");
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, "Skip or replace the null for:\n" + string.Join("\n", failures));
        // The walk found the fields: a populator that stopped reaching them would pass for the wrong reason.
        Assert.True(checkedFields > 60, $"Only {checkedFields} fields were reached.");
    }

    [Fact]
    public void A_null_in_a_field_that_may_be_null_stays_null()
    {
        var request = Load<HttpRequestModel>("""{ "name": "r", "description": null, "events": null }""");
        var variable = Load<Variable>("""{ "key": "k", "currentValue": null }""");

        Assert.Null(request.Description);
        Assert.Null(variable.CurrentValue);
    }

    [Fact]
    public void Fields_missing_from_a_saved_response_load_as_the_default()
    {
        var saved = Load<SavedResponse>("""{ "response": { "statusCode": 200, "cookies": [{ "name": "a" }], "withheldHeaders": [{ "name": "b" }] } }""");

        Assert.Empty(NullFieldWalker.NullsLeftIn(saved, nameof(SavedResponse)));
        Assert.Equal("a", Assert.Single(saved.Response.Cookies).Name);
        Assert.Equal("b", Assert.Single(saved.Response.WithheldHeaders!).Name);
    }

    [Fact]
    public void Nulls_in_a_list_are_dropped_and_the_others_keep_their_order()
    {
        var request = Load<HttpRequestModel>("""
            { "headers": [null, { "key": "a" }, null, { "key": "b" }, { "key": "c" }, null],
              "skippedInheritedHeaders": [null, "x", null, "y"] }
            """);

        Assert.Equal(["a", "b", "c"], request.Headers.Select(h => h.Key));
        Assert.Equal(["x", "y"], request.SkippedInheritedHeaders);
    }

    [Fact]
    public void Nulls_among_the_secrets_are_dropped()
    {
        var secrets = JsonSerializer.Deserialize("""{ "gone": null, "kept": { "a": null, "b": "value" } }""", HermesJson.SecretsByOwner)!;

        var owner = Assert.Single(secrets);
        Assert.Equal("kept", owner.Key);
        Assert.Equal(new KeyValuePair<string, string>("b", "value"), Assert.Single(owner.Value));
    }

    [Fact]
    public void A_null_for_a_number_flag_or_choice_is_still_reported_as_a_damaged_file()
    {
        var file = Path.Combine(_dir, "request.json");
        Directory.CreateDirectory(_dir);
        foreach (var text in new[] { """{ "headers": [{ "enabled": null }] }""", """{ "settings": { "dontSaveResponses": null } }""", """{ "auth": { "type": null } }""", "{ \"headers\": [", "[]" })
        {
            File.WriteAllText(file, text);
            Assert.ThrowsAny<JsonException>(() => JsonFileStore.Read(file, HermesJson.HttpRequestModel));
        }
    }

    [Fact]
    public void What_Hermes_writes_is_the_same_text_as_before()
    {
        foreach (var root in SavedRoots)
        {
            var model = ModelPopulator.Create(root);

            var written = JsonSerializer.Serialize(model, HermesJson.InfoOf(root));
            var generatedOnly = JsonSerializer.Serialize(model, HermesJsonContext.Default.GetTypeInfo(root)!);

            Assert.Equal(generatedOnly.ReplaceLineEndings("\n"), written.ReplaceLineEndings("\n"));
        }
    }

    [Fact]
    public void A_collection_with_null_lists_loads_with_its_secrets_and_its_requests_can_be_prepared()
    {
        var store = new InMemorySecretStore();
        var collection = new CollectionModel
        {
            Name = "c",
            Variables = [new Variable("token", "s3cret") { Type = VariableType.Secret }],
            Items = [new HttpRequestModel { Name = "r", Url = "https://example.test/{{token}}" }],
        };
        var repository = new WorkspaceRepository(_dir, store);
        repository.SaveCollection(collection);
        var file = repository.CollectionFile(collection.Id);
        var document = JsonNode.Parse(File.ReadAllText(file))!;
        var request = document["items"]![0]!.AsObject();
        foreach (var field in new[] { "headers", "pathVariables", "skippedInheritedHeaders", "queryParams", "body", "auth", "settings" })
        {
            request[field] = null;
        }

        document["headers"] = null;
        document["auth"] = null;
        File.WriteAllText(file, document.ToJsonString());

        var reloaded = new WorkspaceRepository(_dir, store);
        var loaded = Assert.Single(reloaded.LoadCollections());
        Assert.Empty(reloaded.LoadErrors);
        var loadedRequest = Assert.IsType<HttpRequestModel>(Assert.Single(loaded.Items));
        var prepared = RequestPreparer.Prepare(loadedRequest, new RequestContext { Collection = loaded });
        Assert.Equal("https://example.test/s3cret", prepared.Url);
    }

    [Fact]
    public void A_collection_whose_items_are_null_loads_with_and_without_secrets()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "collections"));
        var id = Guid.NewGuid();
        var store = new InMemorySecretStore();
        store.Set(id.ToString(), new Dictionary<string, string> { ["x"] = "y" });
        File.WriteAllText(Path.Combine(_dir, "collections", $"{id}.json"), $$"""{ "id": "{{id}}", "name": "c", "items": null, "variables": null }""");

        foreach (var secrets in new SecretStore[] { store, new InMemorySecretStore() })
        {
            var repository = new WorkspaceRepository(_dir, secrets);
            var loaded = Assert.Single(repository.LoadCollections());
            Assert.Empty(repository.LoadErrors);
            Assert.Empty(loaded.Items);
            Assert.Empty(loaded.Variables);

            // Saving writes what the model holds, so the file ends up with empty lists instead of the nulls.
            repository.SaveCollection(loaded);
            var saved = File.ReadAllText(repository.CollectionFile(id));
            Assert.Contains("\"items\": []", saved);
            Assert.DoesNotContain("null", saved);
        }
    }

    private static T Load<T>(string json) where T : class =>
        (T)JsonSerializer.Deserialize(json, HermesJson.InfoOf(typeof(T)))!;
}
