using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Jira.Cloud;

/// <summary>Cloud search (<see cref="CloudSearch"/>). Registered once in <see cref="CoreModule"/>.</summary>
public sealed class CloudSearchModule : IModule
{
    public string Name => "CloudSearch";

    public void Register(IModuleServices services) =>
        services.AddSingleton(sp => new CloudSearch((JiraTransport)sp.GetService(typeof(JiraTransport))!));
}
