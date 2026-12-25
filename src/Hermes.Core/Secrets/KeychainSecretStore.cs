using Hermes.Core.Problems;

namespace Hermes.Core.Secrets;

/// <summary>
/// Secrets in one entry of the OS store: the macOS Keychain, the Linux keyring (libsecret) or a DPAPI-encrypted file on
/// Windows. It only reads and writes the entry it is given; which entry that is, is decided by whoever opens the data
/// folder.
/// </summary>
public sealed class KeychainSecretStore : SecretStore
{
    private readonly IKeychainStorage _storage;
    private readonly string _configDirectory;
    private readonly HostPlatform _platform;

    /// <param name="storage">The entry to read and write.</param>
    /// <param name="configDirectory">Where the secrets file lives on Windows, named when it can't be used.</param>
    /// <param name="platform">Decides how a keychain failure is read.</param>
    internal KeychainSecretStore(IKeychainStorage storage, string configDirectory, HostPlatform platform)
    {
        _storage = storage;
        _configDirectory = configDirectory;
        _platform = platform;
    }

    protected override byte[] Read() => _storage.ReadData();

    protected override void Write(byte[] data) => _storage.WriteData(data);

    protected override ProblemReport DescribeFailure(Exception exception, KeychainOperation operation) =>
        KeychainErrorDescriber.Describe(exception, operation, _platform, _configDirectory);
}
