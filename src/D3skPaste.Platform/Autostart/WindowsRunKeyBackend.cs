using System.Runtime.Versioning;
using Microsoft.Win32;

namespace D3skPaste.Platform.Autostart;

/// <summary>A value under the per-user Run key, named by the identity's autostart entry.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRunKeyBackend(string valueName, string subKey = WindowsRunKeyBackend.RunKey) : IAutostartBackend
{
    public const string RunKey = AutostartModule.RunKeyPath;

    public string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKey);
        return key?.GetValue(valueName) as string;
    }

    public void Write(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(subKey);
        key.SetValue(valueName, command, RegistryValueKind.String);
    }

    public void Delete()
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKey, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }
}
