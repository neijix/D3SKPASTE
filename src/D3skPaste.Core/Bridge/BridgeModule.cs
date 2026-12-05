using D3skPaste.Contracts;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;

namespace D3skPaste.Core.Bridge;

/// <summary>
/// The bridge handler. Registered once in <see cref="CoreModule"/>. The host registers <see cref="IBridgeActions"/>
/// (open a page, quit) and may register a <c>BridgeStatus</c> and an <c>Action&lt;string&gt;</c> log; without a status
/// the build's identity and version are reported.
/// </summary>
public sealed class BridgeModule : IModule
{
    public string Name => "Bridge";

    public void Register(IModuleServices services) =>
        services.AddSingleton(sp => new BridgeHandler(
            (CopyService)sp.GetService(typeof(CopyService))!,
            (SettingsStore)sp.GetService(typeof(SettingsStore))!,
            (IBridgeActions)sp.GetService(typeof(IBridgeActions))!,
            (BridgeStatus?)sp.GetService(typeof(BridgeStatus))
                ?? new BridgeStatus(Identity.Current.Name, typeof(Identity).Assembly.GetName().Version?.ToString() ?? "0.0.0"),
            (Action<string>?)sp.GetService(typeof(Action<string>))));
}
