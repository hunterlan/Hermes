using Microsoft.Identity.Client.Extensions.Msal;
using MsalStorage = Microsoft.Identity.Client.Extensions.Msal.Storage;

namespace Hermes.Core.Secrets;

/// <summary>The keychain library's storage behind <see cref="IKeychainStorage"/>.</summary>
internal sealed class MsalKeychainStorage(MsalStorage storage) : IKeychainStorage
{
    /// <summary>
    /// The entry for <paramref name="key"/>. Its names and attributes are what earlier versions used, so changing any of
    /// them makes the secrets they saved unfindable.
    /// </summary>
    /// <param name="key">The id of the data folder, or the hash of its path for entries from before ids.</param>
    /// <param name="configDirectory">Where the library keeps the encrypted secrets file (used on Windows).</param>
    public static MsalKeychainStorage Open(string key, string configDirectory) => new(OpenMsal(key, configDirectory));

    internal static MsalStorage OpenMsal(string key, string configDirectory) =>
        MsalStorage.Create(new StorageCreationPropertiesBuilder($"secrets-{key}.bin", configDirectory)
            .WithMacKeyChain("Hermes", $"secrets-{key}")
            .WithLinuxKeyring("app.hermes.secrets", MsalCacheHelper.LinuxKeyRingDefaultCollection, "Hermes secrets",
                new KeyValuePair<string, string>("product", "Hermes"),
                new KeyValuePair<string, string>("dataFolder", key))
            .Build());

    public byte[] ReadData() => storage.ReadData();

    public void WriteData(byte[] data) => storage.WriteData(data);

    public void Clear() => storage.Clear();

    public void VerifyPersistence() => storage.VerifyPersistence();
}
