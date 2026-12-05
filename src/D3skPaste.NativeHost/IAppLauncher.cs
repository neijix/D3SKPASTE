using System.Diagnostics;

namespace D3skPaste.NativeHost;

/// <summary>Starts the app when nobody listens on the channel.</summary>
internal interface IAppLauncher
{
    /// <summary>True when a start was requested; false when there is no app to start.</summary>
    bool TryStart();
}

/// <summary>
/// Starts the app executable that sits in the host's own folder: a full path, never a search of PATH
/// and never through a shell. The child gets pipes of its own, so it does not inherit the browser's stdout.
/// </summary>
internal sealed class BesideHostLauncher(string folder) : IAppLauncher
{
    public string ExecutablePath { get; } = Path.Combine(
        Path.GetFullPath(folder),
        OperatingSystem.IsWindows() ? "D3skPaste.exe" : "D3skPaste");

    /// <summary>The flag makes a second instance of the app leave quietly instead of opening the preview.</summary>
    internal const string LaunchFlag = "--from-host";

    internal ProcessStartInfo StartInfo()
    {
        var info = new ProcessStartInfo(ExecutablePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(ExecutablePath)!,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add(LaunchFlag);
        return info;
    }

    public bool TryStart()
    {
        if (!File.Exists(ExecutablePath))
        {
            return false;
        }

        try
        {
            using var process = Process.Start(StartInfo());
            process?.StandardInput.Close();
            return process is not null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return false;
        }
    }
}
