using D3skPaste.Core.Bridge;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Input;
using D3skPaste.Core.Jira;
using D3skPaste.Core.Jira.Cloud;
using D3skPaste.Core.Jira.Fields;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Jira.Server;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Rendering;
using D3skPaste.Core.Rendering.Html;
using D3skPaste.Core.Rendering.Text;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Servers;
using D3skPaste.Core.Settings;

namespace D3skPaste.Core;

/// <summary>
/// Every Core module, registered once here. A row that owns a module replaces its own stub file
/// and never edits this list.
/// </summary>
public sealed class CoreModule : IModule
{
    public static readonly IReadOnlyList<IModule> Parts =
    [
        new RecognizerModule(),
        new ServerRouterModule(),
        new TransportModule(),
        new CloudSearchModule(),
        new ServerSearchModule(),
        new FieldsModule(),
        new IconsModule(),
        new ConnectionTestModule(),
        new HtmlModule(),
        new TextModule(),
        new FormatsModule(),
        new SingleRendererModule(),
        new ListRendererModule(),
        new TableRendererModule(),
        new SettingsModule(),
        new ServersModule(),
        new CopyModule(),
        new BridgeModule(),
    ];

    public string Name => "Core";

    public void Register(IModuleServices services)
    {
        foreach (var part in Parts)
        {
            part.Register(services);
        }
    }
}
