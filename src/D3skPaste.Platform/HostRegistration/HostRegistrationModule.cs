using System.Runtime.Versioning;
using D3skPaste.Core;
using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.HostRegistration;

/// <summary>
/// Native host registration of the running identity (its own host name, so a dev run never touches
/// the installed registration). Registered once in <see cref="PlatformModule"/>.
/// </summary>
public sealed class HostRegistrationModule : IModule
{
    public string Name => "HostRegistration";

    public void Register(IModuleServices services)
    {
        var identity = Identity.Current;
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IHostRegistration>(_ => OperatingSystem.IsWindows() ? WindowsService(identity) : throw new PlatformNotSupportedException());
        }
        else if (OperatingSystem.IsMacOS())
        {
            services.AddSingleton<IHostRegistration>(_ => new MacHostRegistration(identity, MacHostRegistration.DefaultHome()));
        }
    }

    [SupportedOSPlatform("windows")]
    private static WindowsHostRegistration WindowsService(Identity identity) => new(identity, new RegistryHostKeyStore());
}
