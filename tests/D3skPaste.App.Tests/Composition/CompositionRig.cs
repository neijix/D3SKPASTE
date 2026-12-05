using System.Net;
using System.Net.Sockets;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;
using D3skPaste.Tests.Shared;
using D3skPaste.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace D3skPaste.App.Tests.Composition;

/// <summary>A composed app on a free port and a unique channel, with every system seam replaced by a fake.</summary>
internal sealed class CompositionRig : IDisposable, IAsyncDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "d3skpaste-app-" + Guid.NewGuid().ToString("N"));

    public CompositionRig(bool includeUpdater = false, bool withPages = true)
    {
        Directory.CreateDirectory(_folder);
        Port = FreePort();
        Channel = "d3skpaste-test-" + Guid.NewGuid().ToString("N");
        if (withPages)
        {
            File.WriteAllText(Path.Combine(_folder, "index.html"), "<p>pages</p>");
            Pages = new PageAssets(new PhysicalFileProvider(_folder));
        }

        Options = new CompositionOptions(Port, Channel, () => Quits++, Pages, null, includeUpdater, Fakes);
    }

    public int Port { get; }

    public string Channel { get; }

    public PageAssets? Pages { get; }

    public int Quits { get; private set; }

    public FakePageOpener Opener { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public IServiceCollection? Services { get; private set; }

    public CompositionOptions Options { get; }

    public static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private void Fakes(IServiceCollection services)
    {
        Services = services;
        services.AddSingleton<IPageOpener>(Opener);
        services.AddSingleton<IClipboard>(Clipboard);
        services.AddSingleton<ISecretStore>(new InMemorySecretStore());
        services.AddSingleton<IAutostart>(new FakeAutostart());
        services.AddSingleton(new SettingsStore(new SettingsLocation(Path.Combine(_folder, "settings"))));
    }
}
