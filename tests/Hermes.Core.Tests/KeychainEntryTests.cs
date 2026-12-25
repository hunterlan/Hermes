using System.Reflection;
using Hermes.Core.Secrets;
using Hermes.Core.Storage;
using MsalStorage = Microsoft.Identity.Client.Extensions.Msal.Storage;

namespace Hermes.Core.Tests;

/// <summary>
/// Pins the names and attributes of the keychain entry of a data folder. If any of them changes, the secrets saved by
/// an earlier version are no longer found, so they look lost.
/// </summary>
public class KeychainEntryTests
{
    private const string Key = "0123456789abcdef0123456789abcdef";

    [Fact]
    public void The_entry_has_the_names_and_attributes_that_earlier_versions_used()
    {
        var entry = OpenEntry(Key);

        Assert.Equal($"secrets-{Key}.bin", Property(entry, "CacheFileName"));
        Assert.Equal(AppPaths.ConfigDirectory, Property(entry, "CacheDirectory"));
        Assert.Equal(Path.Combine(AppPaths.ConfigDirectory, $"secrets-{Key}.bin"), Property(entry, "CacheFilePath"));
        Assert.Equal("Hermes", Property(entry, "MacKeyChainServiceName"));
        Assert.Equal($"secrets-{Key}", Property(entry, "MacKeyChainAccountName"));
        Assert.Equal("app.hermes.secrets", Property(entry, "KeyringSchemaName"));
        Assert.Equal("default", Property(entry, "KeyringCollection"));
        Assert.Equal("Hermes secrets", Property(entry, "KeyringSecretLabel"));
        Assert.Equal("[product, Hermes]", Property(entry, "KeyringAttribute1"));
        Assert.Equal($"[dataFolder, {Key}]", Property(entry, "KeyringAttribute2"));
        Assert.Equal("False", Property(entry, "UseLinuxUnencryptedFallback"));
        Assert.Equal("False", Property(entry, "UseUnencryptedFallback"));
    }

    [Fact]
    public void Another_key_changes_only_the_parts_that_carry_the_key()
    {
        var first = OpenEntry("aaaa");
        var second = OpenEntry("bbbb");

        Assert.Equal("secrets-aaaa.bin", Property(first, "CacheFileName"));
        Assert.Equal("secrets-bbbb.bin", Property(second, "CacheFileName"));
        Assert.Equal("[dataFolder, bbbb]", Property(second, "KeyringAttribute2"));
        Assert.Equal(Property(first, "MacKeyChainServiceName"), Property(second, "MacKeyChainServiceName"));
        Assert.Equal(Property(first, "KeyringSchemaName"), Property(second, "KeyringSchemaName"));
    }

    // The keychain library's storage is opened by a private method and its creation properties aren't public, so both
    // are read by name.
    private static object OpenEntry(string key)
    {
        var open = typeof(KeychainSecretStore).GetMethod("OpenMsal", BindingFlags.NonPublic | BindingFlags.Static)!;
        var storage = (MsalStorage)open.Invoke(null, [key])!;
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        return storage.GetType().GetProperty("StorageCreationProperties", All)!.GetValue(storage)!;
    }

    private static string? Property(object properties, string name)
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var type = properties.GetType();
        var value = type.GetField(name, All)?.GetValue(properties) ?? type.GetProperty(name, All)?.GetValue(properties);
        return value?.ToString();
    }
}
