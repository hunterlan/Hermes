namespace Hermes.Core.Secrets;

/// <summary>Opens the keychain entry for a key; the real one for the app, a fake in tests.</summary>
internal delegate IKeychainStorage KeychainEntryOpener(string key);
