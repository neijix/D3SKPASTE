using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Settings;

/// <summary>Registers the settings store at the folder this process resolves. Registered once in <see cref="CoreModule"/>.</summary>
public sealed class SettingsModule : IModule
{
    public string Name => "Settings";

    public void Register(IModuleServices services) =>
        services.AddSingleton(_ => new SettingsStore(SettingsLocation.ForThisProcess()));
}
