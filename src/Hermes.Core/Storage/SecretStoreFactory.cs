using System.Security.Cryptography;
using System.Text;
using Hermes.Core.Secrets;

namespace Hermes.Core.Storage;

/// <summary>
/// Opens the secret store of a data folder. Each folder gets its own keychain entry, keyed by the folder's
/// <see cref="WorkspaceIdentity">id</see> so that moving the folder keeps its secrets.
/// </summary>
public sealed class SecretStoreFactory
{
    private readonly HostPlatform _platform;
    private readonly KeychainEntryOpener _open;

    public SecretStoreFactory(HostPlatform platform)
        : this(platform, key => MsalKeychainStorage.Open(key, AppPaths.ConfigDirectory))
    {
    }

    /// <param name="platform">Decides how paths are compared and how a keychain failure is read.</param>
    /// <param name="open">Opens the keychain entry for a key; replaced in tests.</param>
    internal SecretStoreFactory(HostPlatform platform, KeychainEntryOpener open)
    {
        _platform = platform;
        _open = open;
    }

    /// <summary>
    /// The keychain store for <paramref name="dataDirectory"/>, or an unprotected store when the OS has no usable
    /// keychain (e.g. Linux without a keyring). Set <c>HERMES_SECRET_STORE=memory</c> to keep secrets in memory only
    /// (used by tests).
    /// </summary>
    public SecretStore Create(string dataDirectory)
    {
        if (Environment.GetEnvironmentVariable("HERMES_SECRET_STORE") == "memory")
        {
            return new InMemorySecretStore();
        }

        return OpenKeychain(dataDirectory);
    }

    /// <summary>The keychain store for <paramref name="dataDirectory"/>, whatever the environment variable says.</summary>
    internal SecretStore OpenKeychain(string dataDirectory)
    {
        var configDirectory = AppPaths.ConfigDirectory;
        WorkspaceIdentityState identity;
        try
        {
            identity = WorkspaceIdentity.Resolve(dataDirectory, _platform);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SecretStore.Unprotected(IdFileErrorDescriber.Describe(ex, dataDirectory, StorageOperation.Read));
        }

        try
        {
            var storage = _open(identity.Id.ToString("N"));
            storage.VerifyPersistence();

            // A folder new to ids takes the secrets stored under the hash of its path (how entries used to be keyed);
            // a copied folder starts with a copy of the original's secrets.
            var source = identity.IsNew ? _open(PathKey(dataDirectory))
                : identity.CopiedFrom is { } original ? _open(original.ToString("N"))
                : null;
            var data = source?.ReadData() ?? [];
            if (data.Length > 0)
            {
                storage.WriteData(data);
            }
            // The id is recorded only once the secrets are under it (a failure is retried next start), and the
            // path-keyed entry is cleared only after that. The original of a copy keeps its own entry.
            if (identity.NeedsWrite)
            {
                try
                {
                    WorkspaceIdentity.Write(dataDirectory, identity.Id);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return SecretStore.Unprotected(IdFileErrorDescriber.Describe(ex, dataDirectory, StorageOperation.Write));
                }
            }
            if (identity.IsNew && data.Length > 0)
            {
                source!.Clear();
            }

            return new KeychainSecretStore(storage, configDirectory, _platform);
        }
        catch (Exception ex)
        {
            return SecretStore.Unprotected(KeychainErrorDescriber.Describe(ex, KeychainOperation.Open, _platform, configDirectory));
        }
    }

    private static string PathKey(string dataDirectory) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(dataDirectory))))[..12].ToLowerInvariant();
}
