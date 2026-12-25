using System.Text;
using Hermes.Core.Models;
using Hermes.Core.Models.Auth;
using Hermes.Core.Secrets;
using Hermes.Core.Storage;
using Hermes.TestSupport;

namespace Hermes.Core.Tests;

/// <summary>
/// A save writes the keychain and a file. When it fails halfway, the next start must find the values as they were
/// before it, each with the variable or request it belongs to.
/// </summary>
public sealed class SecretSaveFailureTests : IDisposable
{
    private const string NotEnforced = "The operating system doesn't enforce read-only folders here (Windows, or running as root).";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());
    private readonly RecordingStore _store = new();
    private readonly List<ReadOnlyFolder> _locked = [];

    /// <summary>What the next start of Hermes sees.</summary>
    private WorkspaceRepository Restarted => new(_dir, new RecordingStore { Data = _store.Data });

    private static Variable Secret(string key, string value) => new(key, value) { Type = VariableType.Secret };

    private EnvironmentModel SavedEnvironment(params Variable[] variables)
    {
        var environment = new EnvironmentModel { Name = "Staging", Variables = [.. variables] };
        new WorkspaceRepository(_dir, _store).SaveEnvironment(environment);
        return environment;
    }

    private void LockFolder(string name = "")
    {
        var folder = ReadOnlyFolder.Create(Path.Combine(_dir, name));
        _locked.Add(folder);
        Assert.SkipUnless(folder.IsEffective, NotEnforced);
    }

    private void SaveFails(EnvironmentModel environment)
    {
        LockFolder("environments");
        Assert.Throws<UnauthorizedAccessException>(() => new WorkspaceRepository(_dir, _store).SaveEnvironment(environment));
    }

    private string[] VariablesAfterRestart() =>
        Restarted.LoadEnvironments().Single().Variables.Select(v => $"{v.Key}={v.Value} {v.Type}").ToArray();

    [Fact]
    public void A_renamed_secret_variable_keeps_its_value_when_the_save_fails()
    {
        var environment = SavedEnvironment(Secret("token", "s3cret"));
        environment.Variables[0].Key = "apiToken";

        SaveFails(environment);

        Assert.Equal(["token=s3cret Secret"], VariablesAfterRestart());
    }

    [Fact]
    public void A_variable_made_non_secret_keeps_its_value_when_the_save_fails()
    {
        var environment = SavedEnvironment(Secret("token", "s3cret"));
        environment.Variables[0].Type = VariableType.Default;

        SaveFails(environment);

        Assert.Equal(["token=s3cret Secret"], VariablesAfterRestart());
    }

    [Fact]
    public void A_renamed_secret_variable_of_a_collection_keeps_its_value_when_the_save_fails()
    {
        var collection = new CollectionModel { Name = "Pets", Variables = [Secret("token", "s3cret")] };
        new WorkspaceRepository(_dir, _store).SaveCollection(collection);
        collection.Variables[0].Key = "apiToken";
        LockFolder("collections");

        Assert.Throws<UnauthorizedAccessException>(() => new WorkspaceRepository(_dir, _store).SaveCollection(collection));

        var variable = Restarted.LoadCollections().Single().Variables.Single();
        Assert.Equal(("token", "s3cret"), (variable.Key, variable.Value));
    }

    [Fact]
    public void Swapped_names_do_not_swap_the_values_when_the_save_fails()
    {
        var environment = SavedEnvironment(Secret("user", "for-user"), Secret("admin", "for-admin"));
        (environment.Variables[0].Key, environment.Variables[1].Key) = ("admin", "user");

        SaveFails(environment);

        Assert.Equal(["user=for-user Secret", "admin=for-admin Secret"], VariablesAfterRestart());
    }

    [Fact]
    public void A_draft_does_not_get_the_token_of_another_tab_when_the_session_cannot_be_saved()
    {
        static SessionTab Draft(string token) => new()
        {
            RequestDraft = new HttpRequestModel
            {
                Name = token,
                Auth = new AuthConfig { Type = AuthType.Bearer, Bearer = { Token = token } },
            },
        };
        new WorkspaceRepository(_dir, _store).SaveSession(new SessionState { Tabs = [Draft("first"), Draft("second")] });
        LockFolder();

        // The first tab was closed, so the second one takes its place.
        Assert.Throws<UnauthorizedAccessException>(() =>
            new WorkspaceRepository(_dir, _store).SaveSession(new SessionState { Tabs = [Draft("second")] }));

        var drafts = Restarted.LoadSession().Tabs.Select(tab => tab.RequestDraft!);
        Assert.All(drafts, draft => Assert.Equal(draft.Name, draft.Auth.Bearer.Token));
    }

    [Fact]
    public void A_new_secret_is_stored_before_the_file_and_an_old_one_removed_after_it()
    {
        var environment = SavedEnvironment(Secret("token", "s3cret"));
        _store.Writes.Clear();
        environment.Variables[0].Key = "apiToken";

        new WorkspaceRepository(_dir, _store).SaveEnvironment(environment);

        // Stopping between the two leaves both names in the store, so either version of the file finds its value.
        Assert.Collection(_store.Writes,
            both => { Assert.Contains("var/token#1", both); Assert.Contains("var/apiToken#1", both); },
            cleaned => { Assert.DoesNotContain("var/token#1", cleaned); Assert.Contains("var/apiToken#1", cleaned); });
        Assert.Equal(["apiToken=s3cret Secret"], VariablesAfterRestart());
    }

    [Fact]
    public void The_keychain_is_written_once_when_nothing_has_to_be_removed()
    {
        var environment = SavedEnvironment(Secret("token", "s3cret"));
        Assert.Single(_store.Writes);

        environment.Variables[0].Value = "changed";
        environment.Variables.Add(Secret("second", "new"));
        new WorkspaceRepository(_dir, _store).SaveEnvironment(environment);

        Assert.Equal(2, _store.Writes.Count);
    }

    [Fact]
    public void Failing_to_remove_an_old_secret_does_not_lose_the_new_one()
    {
        var environment = SavedEnvironment(Secret("token", "s3cret"));
        environment.Variables[0].Key = "apiToken";
        _store.FailsAfterWrites = _store.Writes.Count + 1;

        new WorkspaceRepository(_dir, _store).SaveEnvironment(environment);

        Assert.False(_store.IsProtected);
        Assert.Equal(["apiToken=s3cret Secret"], VariablesAfterRestart());
    }

    public void Dispose()
    {
        foreach (var folder in _locked)
        {
            folder.Dispose();
        }

        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    /// <summary>A store in memory that keeps every version written, and can start to fail.</summary>
    private sealed class RecordingStore : SecretStore
    {
        public byte[] Data { get; set; } = [];

        public List<string> Writes { get; } = [];

        public int FailsAfterWrites { get; set; } = int.MaxValue;

        protected override byte[] Read() => Data;

        protected override void Write(byte[] data)
        {
            if (Writes.Count >= FailsAfterWrites)
            {
                throw new InvalidOperationException("The keychain is locked.");
            }

            Data = data;
            Writes.Add(Encoding.UTF8.GetString(data));
        }
    }
}
