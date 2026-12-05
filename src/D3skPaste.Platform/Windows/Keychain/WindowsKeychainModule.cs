using D3skPaste.Core;
using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Windows.Keychain;

/// <summary>The Windows secret store (Credential Manager). Registered once in <see cref="PlatformModule"/>.</summary>
public sealed class WindowsKeychainModule : IModule
{
    public string Name => "WindowsKeychain";

    public void Register(IModuleServices services)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        services.AddSingleton<ISecretStore>(_ =>
            new WindowsSecretStore(Identity.Current.KeychainPrefix, new NativeCredentialApi()));
    }
}
