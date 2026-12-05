using D3skPaste.Core;
using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Mac.Keychain;

/// <summary>The secret store on macOS, registered once in <see cref="PlatformModule"/>; nothing elsewhere.</summary>
public sealed class MacKeychainModule : IModule
{
    public string Name => "MacKeychain";

    public void Register(IModuleServices services)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        services.AddSingleton<ISecretStore>(_ => new MacKeychainStore(new MacKeychainNative(), Identity.Current.KeychainPrefix));
    }
}
