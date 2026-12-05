using D3skPaste.Core;

namespace D3skPaste.Platform.HostRegistration;

/// <summary>
/// Windows: <c>&lt;host name&gt;.json</c> beside the host executable with a relative <c>path</c>, and one
/// per-user key for each browser whose default value is that file. A source run needs no admin right.
/// </summary>
public sealed class WindowsHostRegistration(Identity identity, IHostKeyStore keys) : IHostRegistration
{
    public static string ManifestPath(Identity identity, string hostExePath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(hostExePath))!, identity.HostName + ".json");

    public bool Register(string hostExePath)
    {
        var manifest = ManifestPath(identity, hostExePath);
        var changed = HostManifest.WriteIfChanged(manifest, HostManifest.Build(identity, Path.GetFileName(hostExePath)));
        foreach (var browser in HostManifest.Browsers)
        {
            var sub = HostManifest.WindowsKeyPath(browser, identity);
            if (!string.Equals(keys.Get(sub), manifest, StringComparison.OrdinalIgnoreCase))
            {
                keys.Set(sub, manifest);
                changed = true;
            }
        }

        return changed;
    }

    public bool IsRegistered(string hostExePath)
    {
        var manifest = ManifestPath(identity, hostExePath);
        return File.Exists(manifest)
            && File.ReadAllText(manifest) == HostManifest.Build(identity, Path.GetFileName(hostExePath))
            && HostManifest.Browsers.All(b =>
                string.Equals(keys.Get(HostManifest.WindowsKeyPath(b, identity)), manifest, StringComparison.OrdinalIgnoreCase));
    }

    public void Remove(string hostExePath)
    {
        foreach (var browser in HostManifest.Browsers)
        {
            keys.Delete(HostManifest.WindowsKeyPath(browser, identity));
        }

        File.Delete(ManifestPath(identity, hostExePath));
    }
}
