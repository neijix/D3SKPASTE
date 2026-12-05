namespace D3skPaste.Core.Seams;

public enum AutostartState
{
    Off,
    On,

    /// <summary>The entry exists but points at another location of the app.</summary>
    Stale,
}

/// <summary>Start at login, per user, named by the identity.</summary>
public interface IAutostart
{
    AutostartState GetState();

    /// <summary>On writes (or repairs) the entry for the running app; off removes it.</summary>
    void SetEnabled(bool enabled);
}
