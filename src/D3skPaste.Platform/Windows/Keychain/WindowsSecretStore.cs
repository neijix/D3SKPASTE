using System.Runtime.InteropServices;
using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Windows.Keychain;

/// <summary>
/// Jira tokens in Windows Credential Manager, one generic credential per server id, named
/// <c>{prefix}:{name}</c>. No file fallback; a failure is a typed error carrying only the Win32 code.
/// </summary>
internal sealed class WindowsSecretStore : ISecretStore
{
    private const int ErrorNotFound = 1168;
    private const int MaxBlobBytes = 2560; // CRED_MAX_CREDENTIAL_BLOB_SIZE

    private readonly string _prefix;
    private readonly ICredentialApi _api;

    public WindowsSecretStore(string prefix, ICredentialApi api)
    {
        _prefix = prefix;
        _api = api;
    }

    public string? Read(string name)
    {
        int code;
        byte[]? blob;
        try
        {
            code = _api.Read(Target(name), out blob);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            throw Unavailable(-1);
        }

        if (code == ErrorNotFound)
        {
            return null;
        }

        return code == 0 ? Encoding.UTF8.GetString(blob ?? []) : throw Unavailable(code);
    }

    public void Write(string name, string secret)
    {
        var blob = Encoding.UTF8.GetBytes(secret);
        if (blob.Length > MaxBlobBytes)
        {
            throw Unavailable(-2);
        }

        Check(() => _api.Write(Target(name), blob), ignoreNotFound: false);
    }

    public void Delete(string name) => Check(() => _api.Delete(Target(name)), ignoreNotFound: true);

    private static AppException Unavailable(int code) =>
        new(ErrorCode.SecretStoreUnavailable, $"Credential Manager error {code}.");

    private string Target(string name) => $"{_prefix}:{name}";

    private static void Check(Func<int> call, bool ignoreNotFound)
    {
        int code;
        try
        {
            code = call();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            throw Unavailable(-1);
        }

        if (code != 0 && !(ignoreNotFound && code == ErrorNotFound))
        {
            throw Unavailable(code);
        }
    }
}
