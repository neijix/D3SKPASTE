using D3skPaste.Core;

namespace D3skPaste.Platform.HostRegistration;

/// <summary>
/// macOS: one manifest per browser under the user's <c>Library/Application Support</c> with the
/// absolute host path (macOS needs one). Registering again rewrites a manifest whose path went stale
/// because the app moved. The home folder is a parameter so tests never touch the real one.
/// </summary>
public sealed class MacHostRegistration(Identity identity, string home) : IHostRegistration
{
    public static string DefaultHome() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public string ManifestPath(HostBrowser browser) => Path.Combine(
        home, "Library", "Application Support", browser.MacFolder, "NativeMessagingHosts", identity.HostName + ".json");

    public bool Register(string hostExePath)
    {
        var content = HostManifest.Build(identity, Path.GetFullPath(hostExePath));
        var changed = false;
        foreach (var browser in HostManifest.Browsers)
        {
            changed |= HostManifest.WriteIfChanged(ManifestPath(browser), content);
        }

        return changed;
    }

    public bool IsRegistered(string hostExePath)
    {
        var content = HostManifest.Build(identity, Path.GetFullPath(hostExePath));
        return HostManifest.Browsers.All(b => File.Exists(ManifestPath(b)) && File.ReadAllText(ManifestPath(b)) == content);
    }

    public void Remove(string hostExePath)
    {
        foreach (var browser in HostManifest.Browsers)
        {
            File.Delete(ManifestPath(browser));
        }
    }
}
