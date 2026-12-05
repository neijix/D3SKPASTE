using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Autostart;

/// <summary>
/// Start at login for the running app: on writes the entry, off removes it, and an entry that
/// points at another location (the app moved) reads as <see cref="AutostartState.Stale"/> and is
/// repaired by turning it on again.
/// </summary>
public sealed class AutostartService(IAutostartBackend backend, string executablePath, StringComparison comparison) : IAutostart
{
    private readonly string _command = Quote(executablePath);

    public AutostartState GetState()
    {
        var current = backend.Read();
        if (current is null)
        {
            return AutostartState.Off;
        }

        return string.Equals(current, _command, comparison) ? AutostartState.On : AutostartState.Stale;
    }

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            backend.Delete();
            return;
        }

        if (GetState() != AutostartState.On)
        {
            backend.Write(_command);
        }
    }

    internal static string Quote(string path) => "\"" + path + "\"";
}
