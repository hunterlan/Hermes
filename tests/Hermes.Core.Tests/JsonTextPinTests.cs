using System.Text.Json;
using Hermes.Core.Models;
using Hermes.Core.Serialization;
using Hermes.Core.Storage;

namespace Hermes.Core.Tests;

/// <summary>
/// Pins the exact text Hermes writes for environments and workspace.json, and that files written by earlier versions
/// load. A change in the text would rewrite every user's files; a change in reading would lose their data.
/// </summary>
public class JsonTextPinTests : IDisposable
{
    private static readonly Guid EnvironmentId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private const string EnvironmentWithColor = """
        {
          "id": "11111111-1111-1111-1111-111111111111",
          "name": "Prod",
          "variables": [
            {
              "enabled": true,
              "key": "host",
              "value": "x",
              "type": "Default",
              "effectiveValue": "x"
            }
          ],
          "confirmBeforeSend": false,
          "color": "Red"
        }
        """;

    private const string EnvironmentWithoutColor = """
        {
          "id": "11111111-1111-1111-1111-111111111111",
          "name": "Prod",
          "variables": [
            {
              "enabled": true,
              "key": "host",
              "value": "x",
              "type": "Default",
              "effectiveValue": "x"
            }
          ],
          "confirmBeforeSend": false
        }
        """;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());

    private static EnvironmentModel Environment(EnvironmentColor color)
    {
        var environment = new EnvironmentModel { Id = EnvironmentId, Name = "Prod", Color = color };
        environment.Variables.Add(new Variable { Key = "host", Value = "x" });
        return environment;
    }

    [Fact]
    public void An_environment_with_a_colour_is_written_with_the_colour_name_last()
    {
        AssertSameText(EnvironmentWithColor, ModelCloner.Serialize(Environment(EnvironmentColor.Red)));
    }

    [Fact]
    public void An_environment_without_a_colour_is_written_without_the_property()
    {
        AssertSameText(EnvironmentWithoutColor, ModelCloner.Serialize(Environment(EnvironmentColor.None)));
    }

    [Fact]
    public void The_environment_file_has_the_same_text()
    {
        var repository = new WorkspaceRepository(_dir);
        repository.SaveEnvironment(Environment(EnvironmentColor.Red));
        // Written by the file store, which uses the same context as ModelCloner.
        var file = Path.Combine(_dir, "environments", $"{EnvironmentId}.json");

        AssertSameText(EnvironmentWithColor, File.ReadAllText(file).TrimEnd());
    }

    [Theory]
    [InlineData(EnvironmentWithColor, EnvironmentColor.Red)]
    [InlineData(EnvironmentWithoutColor, EnvironmentColor.None)]
    public void Files_written_by_earlier_versions_load(string json, EnvironmentColor color)
    {
        var environment = JsonSerializer.Deserialize(json, HermesJson.EnvironmentModel)!;

        Assert.Equal(EnvironmentId, environment.Id);
        Assert.Equal(color, environment.Color);
        Assert.Equal("x", Assert.Single(environment.Variables).Value);
    }

    [Fact]
    public void Other_enums_are_still_written_as_names()
    {
        var json = ModelCloner.Serialize(Environment(EnvironmentColor.None));

        Assert.Contains("\"type\": \"Default\"", json);
    }

    [Fact]
    public void The_id_file_is_written_as_id_and_full_path()
    {
        Directory.CreateDirectory(_dir);
        var id = Guid.Parse("33333333-3333-3333-3333-333333333333");

        WorkspaceIdentity.Write(_dir, id);

        var path = JsonSerializer.Serialize(Path.GetFullPath(_dir));
        var expected = $$"""
            {
              "id": "33333333-3333-3333-3333-333333333333",
              "path": {{path}}
            }
            """;
        AssertSameText(expected, File.ReadAllText(WorkspaceIdentity.FileFor(_dir)));
    }

    [Fact]
    public void An_id_file_without_a_path_loads_and_is_rewritten_with_one()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(WorkspaceIdentity.FileFor(_dir), """{ "id": "33333333-3333-3333-3333-333333333333" }""");

        var state = WorkspaceIdentity.Resolve(_dir, HostPlatform.Linux);

        Assert.Equal(new WorkspaceIdentityState(Guid.Parse("33333333-3333-3333-3333-333333333333"), IsNew: false, CopiedFrom: null, NeedsWrite: true), state);
    }

    [Fact]
    public void An_id_file_with_the_current_path_loads_and_needs_no_rewrite()
    {
        Directory.CreateDirectory(_dir);
        var path = JsonSerializer.Serialize(Path.GetFullPath(_dir));
        File.WriteAllText(WorkspaceIdentity.FileFor(_dir), $$"""{ "id": "33333333-3333-3333-3333-333333333333", "path": {{path}} }""");

        var state = WorkspaceIdentity.Resolve(_dir, HostPlatform.Linux);

        Assert.Equal(new WorkspaceIdentityState(Guid.Parse("33333333-3333-3333-3333-333333333333"), IsNew: false, CopiedFrom: null, NeedsWrite: false), state);
    }

    // Both sides: on Windows Git checks this file out with \r\n, so the expected text has them too.
    private static void AssertSameText(string expected, string actual) =>
        Assert.Equal(expected.ReplaceLineEndings("\n"), actual.ReplaceLineEndings("\n"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
