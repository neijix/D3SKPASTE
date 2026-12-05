using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Mac.Keychain;

/// <summary>
/// The secret store on the macOS keychain: one generic password per name, its service the identity's
/// keychain prefix, its account the name. No file fallback; a failure is a typed error without the secret.
/// </summary>
internal sealed class MacKeychainStore : ISecretStore
{
    private readonly IMacKeychainNative _native;
    private readonly byte[] _service;

    public MacKeychainStore(IMacKeychainNative native, string prefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        _native = native;
        _service = Encoding.UTF8.GetBytes(prefix);
    }

    public string? Read(string name)
    {
        var account = Account(name);
        byte[]? password = null;
        var status = Guard("Reading the keychain", () => _native.Find(_service, account, out password));
        if (status == MacKeychainStatus.ItemNotFound)
        {
            return null;
        }

        if (status != MacKeychainStatus.Ok || password is null)
        {
            throw MacKeychainStatus.Unavailable("Reading the keychain", status);
        }

        try
        {
            return new UTF8Encoding(false, true).GetString(password);
        }
        catch (DecoderFallbackException)
        {
            throw new AppException(ErrorCode.SecretStoreUnavailable, "the stored entry is not text");
        }
        finally
        {
            Array.Clear(password);
        }
    }

    public void Write(string name, string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var account = Account(name);
        var password = Encoding.UTF8.GetBytes(secret);
        try
        {
            var status = Guard("Writing the keychain", () => _native.Add(_service, account, password));
            if (status == MacKeychainStatus.DuplicateItem)
            {
                status = Guard("Writing the keychain", () => _native.Modify(_service, account, password));
            }

            if (status != MacKeychainStatus.Ok)
            {
                throw MacKeychainStatus.Unavailable("Writing the keychain", status);
            }
        }
        finally
        {
            Array.Clear(password);
        }
    }

    public void Delete(string name)
    {
        var account = Account(name);
        var status = Guard("Deleting from the keychain", () => _native.Delete(_service, account));
        if (status is not (MacKeychainStatus.Ok or MacKeychainStatus.ItemNotFound))
        {
            throw MacKeychainStatus.Unavailable("Deleting from the keychain", status);
        }
    }

    private static byte[] Account(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        return Encoding.UTF8.GetBytes(name);
    }

    // A missing library or entry point (not a Mac, or a framework change) is "unavailable", not a crash.
    private static int Guard(string operation, Func<int> call)
    {
        try
        {
            return call();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or TypeLoadException)
        {
            throw MacKeychainStatus.Unavailable(operation, e);
        }
    }
}
