using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Jira.Server;

/// <summary>Search on Server / Data Center. Registered once in <see cref="CoreModule"/>.</summary>
public sealed class ServerSearchModule : IModule
{
    public string Name => "ServerSearch";

    public void Register(IModuleServices services) =>
        services.AddSingleton(sp => new ServerSearch((JiraTransport)sp.GetService(typeof(JiraTransport))!));
}
