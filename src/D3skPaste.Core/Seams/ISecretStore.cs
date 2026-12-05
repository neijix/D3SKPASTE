namespace D3skPaste.Core.Seams;

/// <summary>
/// The OS keychain, the only place a Jira token lives. Entries sit under the identity's keychain
/// prefix; <c>name</c> is the server id. No file fallback. Every method throws
/// <see cref="D3skPaste.Contracts.AppException"/> (<c>SecretStoreUnavailable</c>) when the keychain
/// cannot be used; the exception never contains the secret.
/// </summary>
public interface ISecretStore
{
    /// <summary>The secret, or null when there is none.</summary>
    string? Read(string name);

    void Write(string name, string secret);

    /// <summary>Deleting a missing entry is not an error.</summary>
    void Delete(string name);
}
