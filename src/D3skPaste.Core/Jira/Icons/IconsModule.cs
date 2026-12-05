using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Jira.Icons;

/// <summary>Issue-type icons, fetched once per run. Registered once in <see cref="CoreModule"/>.</summary>
public sealed class IconsModule : IModule
{
    public string Name => "Icons";

    public void Register(IModuleServices services) =>
        services.AddSingleton(sp => new IssueIconService((IHttp)sp.GetService(typeof(IHttp))!, (ISecretStore)sp.GetService(typeof(ISecretStore))!));
}
