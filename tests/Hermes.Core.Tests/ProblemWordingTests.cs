using Hermes.Core.Import;
using Hermes.Core.Secrets;
using Hermes.Core.Storage;
using Microsoft.Identity.Client.Extensions.Msal;

namespace Hermes.Core.Tests;

/// <summary>
/// Pins, character for character, the problem texts of Import, the secret store and the keychain, which the user reads
/// in dialogs. Moving these types between folders or base types must not change a single one.
/// </summary>
public class ProblemWordingTests : IDisposable
{
    private const string PlainTextTail = "Hermes now keeps secret values as plain text.";
    private const string Restart = "then restart Hermes.";
    private const string MsalType = "Microsoft.Identity.Client.Extensions.Msal.MsalCachePersistenceException";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "hermes-tests-" + Guid.NewGuid());

    public ProblemWordingTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Every_import_problem_has_its_exact_summary_next_step_and_details()
    {
        var invalid = Assert.Single(Import("{\n \"a\": ", "pets.json").Errors);
        Assert.Equal("pets.json isn't valid JSON (line 2, column 7).", invalid.Summary);
        Assert.Null(invalid.NextStep);
        Assert.Null(invalid.Location);
        Assert.Equal("pets.json isn't valid JSON (line 2, column 7).", invalid.Message);
        Assert.StartsWith("Source: pets.json\nError: System.Text.Json.JsonReaderException: ", invalid.Details);

        var twice = Assert.Single(Import("{\"info\": {\"name\": \"a\", \"name\": \"b\"}, \"item\": []}", "dup.json").Errors);
        Assert.Equal("dup.json has a key that appears twice in the same object.", twice.Summary);
        Assert.Null(twice.NextStep);

        var unrecognized = Assert.Single(Import("{\"hello\": 1}", "x.json").Errors);
        Assert.Equal("x.json: unrecognized format. Supported: Postman Collection v2.0/v2.1, Postman environment, cURL.", unrecognized.Summary);
        Assert.Null(unrecognized.NextStep);
        Assert.Equal(unrecognized.Summary, unrecognized.Details);
        Assert.Null(unrecognized.Location);

        var nothing = Assert.Single(Import("{ \"item\": [] }", "c.json").Errors);
        Assert.Equal("c.json: The collection has no `info` section. Nothing was imported from it.", nothing.Message);
        Assert.Equal(nothing.Summary, nothing.Details);

        var skipped = Import("""{"info":{"name":"P"},"item":["text",{"name":"N","request":{"method":"POST"}}]}""", "p.json").Errors;
        Assert.Equal(2, skipped.Count);
        Assert.Equal("p.json: The request \"N\" has no URL (at item[1].request.url); it was imported without one.", skipped[0].Summary);
        Assert.Equal("p.json: An item must be an object, not a list or a single value (at item[0]). That item was skipped, the rest was imported.", skipped[1].Summary);
        Assert.All(skipped, error => Assert.Null(error.NextStep));
    }

    [Fact]
    public void An_unexpected_import_exception_has_the_bug_wording_and_source_in_details()
    {
        var result = new ImportResult();

        ImportService.Guarded(result, "pets.json", () => throw new NullReferenceException("Object reference not set."));

        var error = Assert.Single(result.Errors);
        Assert.Equal("Hermes couldn't import pets.json. This is a bug; please report it.", error.Summary);
        Assert.Null(error.NextStep);
        Assert.Null(error.Location);
        Assert.StartsWith("Source: pets.json\nError: System.NullReferenceException: Object reference not set.", error.Details);
    }

    [Fact]
    public void A_plain_unprotected_reason_is_shown_as_it_is()
    {
        var store = SecretStore.Unprotected("No keyring here.");

        var problem = store.UnprotectedProblem!;
        Assert.Equal("No keyring here.", problem.Summary);
        Assert.Null(problem.NextStep);
        Assert.Equal("No keyring here.", problem.Details);
        Assert.Null(problem.Location);
        Assert.Equal("No keyring here.", problem.Message);
    }

    [Fact]
    public void A_missing_secret_store_says_so()
    {
        var problem = new WorkspaceRepository(_dir).Secrets.UnprotectedProblem!;

        Assert.Equal("No secret store configured.", problem.Summary);
        Assert.Equal("No secret store configured.", problem.Details);
    }

    [Fact]
    public void The_keychain_wording_for_every_reason_is_exact()
    {
        var configDirectory = AppPaths.ConfigDirectory;
        var cases = new (Exception Exception, KeychainPlatform Platform, string Reason, string NextStep)[]
        {
            (new DllNotFoundException("lib"), KeychainPlatform.Linux, "libsecret isn't installed.",
                $"Install libsecret and a keyring service (e.g. GNOME Keyring or KWallet), {Restart}"),
            (new MsalCachePersistenceException("m"), KeychainPlatform.Linux,
                "No keyring service seems to be running (e.g. GNOME Keyring or KWallet).",
                $"Install or start one, {Restart}"),
            (new MsalCachePersistenceException("Error code: -25293"), KeychainPlatform.MacOS, "Keychain access was denied.",
                $"Allow access when macOS asks, or check Keychain Access, {Restart}"),
            (new MsalCachePersistenceException("Error code: -25308"), KeychainPlatform.MacOS,
                "macOS can't ask for keychain access right now.",
                $"Unlock the keychain in Keychain Access and start Hermes from your desktop session, {Restart}"),
            (new MsalCachePersistenceException("Error code: -128"), KeychainPlatform.MacOS, "Keychain access was cancelled.",
                $"Allow access when macOS asks, {Restart}"),
            (new MsalCachePersistenceException("Error code: -25294"), KeychainPlatform.MacOS, "The keychain wasn't found.",
                $"Open Keychain Access and check that your login keychain exists, {Restart}"),
            (new MsalCachePersistenceException("m"), KeychainPlatform.MacOS, "The system keychain isn't available.",
                "Restart Hermes. If it keeps happening, copy the details when you report it."),
            (new MsalCachePersistenceException("m", new System.Security.Cryptography.CryptographicException("c")),
                KeychainPlatform.Windows, "Windows couldn't encrypt the secrets for your account.",
                $"Check that you're signed in to your own Windows account, {Restart}"),
            (new MsalCachePersistenceException("m", new IOException("io")), KeychainPlatform.Windows,
                "Hermes couldn't read or write its encrypted secrets file.",
                $"Check that Hermes can write to {configDirectory}, {Restart}"),
            (new MsalCachePersistenceException("m", new System.Text.Json.JsonException("j")), KeychainPlatform.Linux,
                "The stored secrets aren't in a form Hermes can read.", "Copy the details when you report it."),
            (new MsalCachePersistenceException("m"), KeychainPlatform.Other, "The system keychain isn't available.",
                "Restart Hermes. If it keeps happening, copy the details when you report it."),
        };

        foreach (var (exception, platform, reason, nextStep) in cases)
        {
            var open = KeychainErrorDescriber.Describe(exception, KeychainOperation.Open, platform, configDirectory);
            Assert.Equal(reason, open.Summary);
            Assert.Equal(nextStep, open.NextStep);
            Assert.Null(open.Location);
            Assert.Equal($"{reason} {nextStep}", open.Message);

            var read = KeychainErrorDescriber.Describe(exception, KeychainOperation.Read, platform, configDirectory);
            Assert.Equal($"Reading secrets from the keychain failed: {reason} {PlainTextTail}", read.Summary);
            Assert.Equal(nextStep, read.NextStep);

            var write = KeychainErrorDescriber.Describe(exception, KeychainOperation.Write, platform, configDirectory);
            Assert.Equal($"Saving secrets to the keychain failed: {reason} {PlainTextTail}", write.Summary);
            Assert.Equal(nextStep, write.NextStep);
        }
    }

    [Fact]
    public void The_keychain_details_list_operation_platform_and_the_whole_exception_chain()
    {
        var failure = new MsalCachePersistenceException("outer", new IOException("inner"));

        var details = KeychainErrorDescriber.Describe(failure, KeychainOperation.Write, KeychainPlatform.Windows).Details;

        Assert.Equal(
            $"Operation: Write\nPlatform: Windows\nError: {MsalType}: outer\nCaused by: System.IO.IOException: inner", details);
    }

    [Fact]
    public void The_problem_of_a_store_that_fails_to_open_is_the_open_wording_with_its_details()
    {
        var store = SecretStoreFactory.Create(_dir, _ => throw new DllNotFoundException("libsecret-1.so.0"));

        var problem = store.UnprotectedProblem!;
        var platform = KeychainFailureClassifier.CurrentPlatform;
        Assert.Equal(
            $"Operation: Open\nPlatform: {platform}\nError: System.DllNotFoundException: libsecret-1.so.0", problem.Details);
        Assert.Null(problem.Location);
    }

    [Fact]
    public void A_damaged_id_file_has_its_exact_wording_and_the_file_as_location()
    {
        var idFile = WorkspaceIdentity.FileFor(_dir);
        File.WriteAllText(idFile, "{ not json");

        var problem = SecretStoreFactory.Create(_dir, _ => new NoStorage()).UnprotectedProblem!;

        Assert.Equal("The data folder's id file couldn't be loaded: it isn't valid JSON (line 1, column 3).", problem.Summary);
        Assert.Equal(
            "Reveal the file to repair it, then restart Hermes. If you delete it, the folder gets a new id and its old secrets are no longer found.",
            problem.NextStep);
        Assert.Equal(idFile, problem.Location);
        Assert.Contains("JsonException", problem.Details);
    }

    [Fact]
    public void An_id_file_that_cannot_be_written_has_its_exact_wording()
    {
        var idFile = WorkspaceIdentity.FileFor(_dir);
        Directory.CreateDirectory(idFile);

        var problem = SecretStoreFactory.Create(_dir, _ => new NoStorage()).UnprotectedProblem!;

        Assert.Equal(idFile, problem.Location);
        Assert.StartsWith("The data folder's id file couldn't be ", problem.Summary);
        Assert.Contains(idFile, problem.Details);
    }

    private static ImportResult Import(string text, string source)
    {
        var result = new ImportResult();
        ImportService.ImportText(text, result, source);
        return result;
    }

    private sealed class NoStorage : IKeychainStorage
    {
        public byte[] ReadData() => [];

        public void WriteData(byte[] data)
        {
        }

        public void Clear()
        {
        }

        public void VerifyPersistence()
        {
        }
    }
}
