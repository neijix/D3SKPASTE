namespace D3skPaste.Platform.Mac.Keychain;

/// <summary>
/// The generic-password calls of Security.framework, as OSStatus codes. The seam of the store: the
/// real one is <see cref="MacKeychainNative"/>, tests use a fake. Service and account are UTF-8.
/// </summary>
internal interface IMacKeychainNative
{
    /// <summary>Reads the password; <paramref name="password"/> is set only when the status is 0.</summary>
    int Find(byte[] service, byte[] account, out byte[]? password);

    /// <summary>Adds an entry; <see cref="MacKeychainStatus.DuplicateItem"/> when it exists.</summary>
    int Add(byte[] service, byte[] account, byte[] password);

    /// <summary>Replaces the password of an existing entry.</summary>
    int Modify(byte[] service, byte[] account, byte[] password);

    /// <summary>Deletes an entry; <see cref="MacKeychainStatus.ItemNotFound"/> when there is none.</summary>
    int Delete(byte[] service, byte[] account);
}
