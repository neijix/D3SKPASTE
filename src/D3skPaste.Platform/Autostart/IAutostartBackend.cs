namespace D3skPaste.Platform.Autostart;

/// <summary>Where one start-at-login entry lives (a Run value, a LaunchAgent file): the OS-specific part.</summary>
public interface IAutostartBackend
{
    /// <summary>The command the entry launches, or null when there is no entry.</summary>
    string? Read();

    void Write(string command);

    void Delete();
}
