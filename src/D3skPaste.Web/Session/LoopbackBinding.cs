using System.Net;
using D3skPaste.Core;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace D3skPaste.Web.Session;

/// <summary>The page server listens on the IPv4 loopback address and one port, never on another interface.</summary>
public static class LoopbackBinding
{
    /// <summary>The port of the running identity.</summary>
    public static int DefaultPort => Identity.Current.Port;

    /// <summary>Clears any other listener and binds <see cref="IPAddress.Loopback"/> on <paramref name="port"/> (0 picks a free one).</summary>
    public static void Listen(KestrelServerOptions options, int? port = null) =>
        options.Listen(IPAddress.Loopback, port ?? DefaultPort);
}
