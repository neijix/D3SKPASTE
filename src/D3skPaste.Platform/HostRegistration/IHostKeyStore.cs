using System.Runtime.Versioning;
using Microsoft.Win32;

namespace D3skPaste.Platform.HostRegistration;

/// <summary>The default value of per-user registry keys; a seam so fast tests never touch the registry.</summary>
public interface IHostKeyStore
{
    string? Get(string subKey);

    void Set(string subKey, string value);

    void Delete(string subKey);
}

/// <summary>HKCU below a software root: <c>Software</c> for real, a throwaway key in a slow test.</summary>
[SupportedOSPlatform("windows")]
public sealed class RegistryHostKeyStore(string root = "Software") : IHostKeyStore
{
    public string? Get(string subKey)
    {
        using var key = Registry.CurrentUser.OpenSubKey(root + "\\" + subKey);
        return key?.GetValue(null) as string;
    }

    public void Set(string subKey, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(root + "\\" + subKey);
        key.SetValue(null, value, RegistryValueKind.String);
    }

    public void Delete(string subKey) => Registry.CurrentUser.DeleteSubKey(root + "\\" + subKey, throwOnMissingSubKey: false);
}
