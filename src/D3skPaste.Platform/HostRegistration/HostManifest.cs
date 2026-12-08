using System.Text.Json;
using D3skPaste.Core;

namespace D3skPaste.Platform.HostRegistration;

/// <summary>One browser that reads native messaging manifests from a per-user place.</summary>
/// <param name="Name">Display name.</param>
/// <param name="WindowsKey">Key under <c>HKCU\Software</c> (backslashes).</param>
/// <param name="MacFolder">Folder under <c>~/Library/Application Support</c> (forward slashes).</param>
public sealed record HostBrowser(string Name, string WindowsKey, string MacFolder);

/// <summary>The native messaging manifest of one identity: its host name and only its extension's origins.</summary>
public static class HostManifest
{
    public static readonly IReadOnlyList<HostBrowser> Browsers =
    [
        new("Chrome", @"Google\Chrome", "Google/Chrome"),
        new("Edge", @"Microsoft\Edge", "Microsoft Edge"),
        new("Brave", @"BraveSoftware\Brave-Browser", "BraveSoftware/Brave-Browser"),
    ];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>The origin Chromium matches against the calling extension, with the trailing slash it requires.</summary>
    public static string AllowedOrigin(Identity identity) => Origin(identity.ExtensionId);

    /// <summary>Every origin the host accepts: the current extension's first, then those of older builds.</summary>
    public static IReadOnlyList<string> AllowedOrigins(Identity identity) => [.. identity.ExtensionIds.Select(Origin)];

    private static string Origin(string extensionId) => $"chrome-extension://{extensionId}/";

    /// <summary>The manifest text; <paramref name="path"/> is relative to the manifest on Windows, absolute on macOS.</summary>
    public static string Build(Identity identity, string path) => JsonSerializer.Serialize(
        new Dictionary<string, object>
        {
            ["name"] = identity.HostName,
            ["description"] = $"{identity.ExtensionName} native host",
            ["path"] = path,
            ["type"] = "stdio",
            ["allowed_origins"] = AllowedOrigins(identity),
        },
        Indented) + "\n";

    /// <summary>The registry key (below the software root) one browser reads for a host.</summary>
    public static string WindowsKeyPath(HostBrowser browser, Identity identity) =>
        $@"{browser.WindowsKey}\NativeMessagingHosts\{identity.HostName}";

    /// <summary>Writes the file only when its content differs; returns whether it changed.</summary>
    internal static bool WriteIfChanged(string path, string content)
    {
        if (File.Exists(path) && File.ReadAllText(path) == content)
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, content);
        File.Move(temp, path, overwrite: true);
        return true;
    }
}
