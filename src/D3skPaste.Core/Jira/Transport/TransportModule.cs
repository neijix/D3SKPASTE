using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Jira.Transport;

/// <summary>The Jira transport, shared by the Cloud and Server search and the connection test.</summary>
public sealed class TransportModule : IModule
{
    public string Name => "Transport";

    public void Register(IModuleServices services) =>
        services.AddSingleton(sp => new JiraTransport((IHttp)sp.GetService(typeof(IHttp))!, (ISecretStore)sp.GetService(typeof(ISecretStore))!));
}
