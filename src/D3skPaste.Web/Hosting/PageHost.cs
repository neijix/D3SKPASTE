using System.Net.Sockets;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace D3skPaste.Web.Hosting;

/// <summary>
/// Builds and starts the one page server: Kestrel on the IPv4 loopback address and the identity's port, the web
/// module, the page files. Nothing else listens; request bodies, headers and tokens are never logged.
/// </summary>
public static class PageHost
{
    /// <summary>
    /// Builds the host. <paramref name="port"/> is for tests (0 picks a free port): the session gate still expects the
    /// identity's port in the <c>Host</c> header. <paramref name="configure"/> may swap the server (a test server).
    /// </summary>
    public static WebApplication Build(PageAssets? pages = null, int? port = null, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            LoopbackBinding.Listen(options, port);
        });

        // The framework logs a failed request with its exception and path: keep errors, drop the rest. The handler
        // logs the exception type only (HostingModule).
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.AspNetCore.Diagnostics", LogLevel.None);

        WebModule.AddServices(builder.Services);
        var module = new WebModule();
        module.Register(new Services(builder.Services));
        if (pages is not null)
        {
            builder.Services.AddSingleton(pages);
        }

        configure?.Invoke(builder);
        var app = builder.Build();
        WebModule.Configure(app);
        return app;
    }

    /// <summary>Starts listening; a port held by another process is the typed <c>PortInUse</c> error.</summary>
    public static async Task StartAsync(WebApplication app, CancellationToken cancellation = default)
    {
        try
        {
            await app.StartAsync(cancellation);
        }
        catch (Exception e) when (IsAddressInUse(e))
        {
            throw new AppException(ErrorCode.PortInUse);
        }
    }

    private static bool IsAddressInUse(Exception? error)
    {
        for (; error is not null; error = error.InnerException)
        {
            if (error is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse })
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Services(IServiceCollection services) : IModuleServices
    {
        public void AddSingleton<TService>(Func<IServiceProvider, TService> factory)
            where TService : class =>
            services.AddSingleton(factory);
    }
}
