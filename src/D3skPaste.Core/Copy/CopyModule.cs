using D3skPaste.Core.Jira.Cloud;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Jira.Server;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;

namespace D3skPaste.Core.Copy;

/// <summary>Resolve and copy: the copy service and its preview store. Registered once in <see cref="CoreModule"/>.</summary>
public sealed class CopyModule : IModule
{
    public string Name => "Copy";

    public void Register(IModuleServices services)
    {
        services.AddSingleton(_ => new PreviewStore());
        services.AddSingleton(sp => new CopyService(
            (SettingsStore)sp.GetService(typeof(SettingsStore))!,
            (CloudSearch)sp.GetService(typeof(CloudSearch))!,
            (ServerSearch)sp.GetService(typeof(ServerSearch))!,
            (IssueIconService)sp.GetService(typeof(IssueIconService))!,
            (IClipboard)sp.GetService(typeof(IClipboard))!,
            (PreviewStore)sp.GetService(typeof(PreviewStore))!));
    }
}
