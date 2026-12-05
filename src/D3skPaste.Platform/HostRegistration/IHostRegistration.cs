namespace D3skPaste.Platform.HostRegistration;

/// <summary>Registers the identity's native host with the browsers of the current user, and takes it away again.</summary>
public interface IHostRegistration
{
    /// <summary>Writes the manifest and points every browser at it; returns false when nothing needed a change.</summary>
    bool Register(string hostExePath);

    /// <summary>True when every browser already points at a manifest naming this host executable.</summary>
    bool IsRegistered(string hostExePath);

    /// <summary>Removes this identity's manifest and keys only; another identity's registration is never touched.</summary>
    void Remove(string hostExePath);
}
