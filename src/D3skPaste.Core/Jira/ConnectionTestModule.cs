using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Jira;

/// <summary>The connection test of one server. Registered once in <see cref="CoreModule"/>.</summary>
public sealed class ConnectionTestModule : IModule
{
    public string Name => "ConnectionTest";

    public void Register(IModuleServices services) =>
        services.AddSingleton(sp => new ConnectionTest((JiraTransport)sp.GetService(typeof(JiraTransport))!));
}
