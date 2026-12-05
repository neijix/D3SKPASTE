using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;

namespace D3skPaste.Core.Servers;

/// <summary>The servers service over the settings store and the keychain. Registered once in <see cref="CoreModule"/>.</summary>
public sealed class ServersModule : IModule
{
    public string Name => "Servers";

    public void Register(IModuleServices services) =>
        services.AddSingleton(sp => new ServersService((SettingsStore)sp.GetService(typeof(SettingsStore))!, (ISecretStore)sp.GetService(typeof(ISecretStore))!));
}
