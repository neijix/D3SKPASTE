using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Ipc;

/// <summary>The local channel (row 24): <see cref="LocalChannelServer"/> and <see cref="LocalChannelClient"/> are plain types the app and the native host construct; nothing is shared through the container.</summary>
public sealed class IpcModule : IModule
{
    public string Name => "Ipc";

    public void Register(IModuleServices services)
    {
    }
}
