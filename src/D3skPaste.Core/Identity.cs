using System.Reflection;
using System.Security.Cryptography;

namespace D3skPaste.Core;

/// <summary>
/// What tells an installed copy from a source run, fixed at build time (the <c>D3skIdentity</c> build
/// property; only release.json sets <c>installed</c>). The two never share a lock, port, host name,
/// cookie, keychain entry or extension, so they can run side by side.
/// </summary>
public sealed class Identity
{
    // The installed key is the Chrome Web Store item's (the store keeps the private half); the dev key is a
    // throwaway (its private half was discarded). tests/fixtures/identity holds them too.
    private const string InstalledKey =
        "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAyxnjqbTJCRC6psMRdZg/XO7vaIKOsMQtHVhiIv9PnjFYq22QtBLu1Pwf2GL/q4popH0F/7TbbQ5AXh89IP+fTLmxTKOmFF3Pad/Im9C2JN8kQg8hL5lKEIKAAZV0p/iEDxZHEjt1OsdvXoHUZLu0t3+8r9GwFnODE+d2/CFlvKrKPt25x/vOyVhKOZYZK6C+wVWbRMNOIFTyqbp+NVPbwFzMToYfsv41mcRBcI2Kerv5GkIgFPGqbS1DSiFJED6ucXuvJxFRLjKqNg0lY8IfYZSiCjSGPWFm4ZIFZEcSvZlTmLczAedynhgOzwaQMikgPofL0jCsFgLRpS/k2QaerwIDAQAB";

    /// <summary>The installed extension id up to 0.1.2, loaded unpacked with a throwaway key: still allowed to call the host.</summary>
    private const string LegacyInstalledId = "flhihkibakofafoafkncfdnicjpgphjp";

    private const string StoreDetailUrl = "https://chromewebstore.google.com/detail/";

    private const string DevKey =
        "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAr6PyfOqeyp97QbY/GScSWSRLbvlOSwk/9EfEklD+gllWJ6ZmNNBvNzoKZTiwozPRSXAmrWM+FnjnTUJkGrhu9WFHzhMXZlOWeRYKoExvlCJhO8If4bYHqTJaQmLhC7pzqDhKV0u4niXSSfEjCMpRcJw0uWJ1HKSoeOLbdmdErfXh0AmqJi1dHs6RlIhfBydoWne9P6iInwCGlEF3AnE8s6IW67yrJ9nlr6NZjr57xwTP9Ig/bkqqDW3w+xXzuFZRJZcqSKZy/yrUpZ4iec9S2Qw/epvDqYmx2OHxMEazLflGtRcETB2EqOxIkzCfWdc4G2pnAZBVmk7ocOUQq8NX2QIDAQAB";

    public static readonly Identity Installed = new(
        "installed", "d3skpaste", 4870, "io.d3skpaste.host", "D3SKPASTE", "d3skpaste_session", "D3SKPASTE", InstalledKey, true,
        [LegacyInstalledId], fromStore: true);

    public static readonly Identity Dev = new(
        "dev", "d3skpaste-dev", 4871, "io.d3skpaste.host.dev", "D3SKPASTE dev", "d3skpaste_dev_session", "D3SKPASTE-dev", DevKey, false,
        [], fromStore: false);

    private readonly string _instancePrefix;

    private Identity(
        string name,
        string instancePrefix,
        int port,
        string hostName,
        string extensionName,
        string sessionCookieName,
        string keychainPrefix,
        string extensionPublicKey,
        bool installed,
        IReadOnlyList<string> legacyExtensionIds,
        bool fromStore)
    {
        Name = name;
        _instancePrefix = instancePrefix;
        Port = port;
        HostName = hostName;
        ExtensionName = extensionName;
        SessionCookieName = sessionCookieName;
        KeychainPrefix = keychainPrefix;
        ExtensionPublicKey = extensionPublicKey;
        ExtensionId = DeriveExtensionId(extensionPublicKey);
        ExtensionIds = [ExtensionId, .. legacyExtensionIds];
        ExtensionStoreUrl = fromStore ? StoreDetailUrl + ExtensionId : null;
        IsInstalled = installed;
    }

    /// <summary>The identity this build was made with; <c>dev</c> unless the build property says <c>installed</c>.</summary>
    public static Identity Current { get; } = FromName(
        typeof(Identity).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "D3skIdentity")?.Value ?? "dev");

    /// <summary><c>installed</c> or <c>dev</c>.</summary>
    public string Name { get; }

    public bool IsInstalled { get; }

    /// <summary>Loopback port of the page server.</summary>
    public int Port { get; }

    /// <summary>Native Messaging host name.</summary>
    public string HostName { get; }

    /// <summary>Base64 DER public key put in the extension manifest as <c>key</c>.</summary>
    public string ExtensionPublicKey { get; }

    /// <summary>The extension id derived from <see cref="ExtensionPublicKey"/>.</summary>
    public string ExtensionId { get; }

    /// <summary>Every id the host accepts as caller: <see cref="ExtensionId"/> first, then the ids of older builds.</summary>
    public IReadOnlyList<string> ExtensionIds { get; }

    /// <summary>The Chrome Web Store page of the extension; null when it is loaded unpacked (dev).</summary>
    public string? ExtensionStoreUrl { get; }

    public string ExtensionName { get; }

    public string SessionCookieName { get; }

    /// <summary>Prefix of every keychain entry.</summary>
    public string KeychainPrefix { get; }

    /// <summary>Name of the start-at-login entry.</summary>
    public string AutostartEntry => KeychainPrefix;

    /// <summary>Only an installed copy applies updates.</summary>
    public bool CanApplyUpdate => IsInstalled;

    /// <summary>A source run keeps settings in the checkout's <c>config.local/</c>; an installed copy in the per-user app-data folder.</summary>
    public bool UsesCheckoutConfig => !IsInstalled;

    public static Identity FromName(string name) => name switch
    {
        "installed" => Installed,
        "dev" => Dev,
        _ => throw new ArgumentException($"Unknown identity '{name}': use 'installed' or 'dev'.", nameof(name)),
    };

    /// <summary>The name of the single-instance lock and of the local channel for one user.</summary>
    public string InstanceName(string userId) => $"{_instancePrefix}-{userId}";

    /// <summary>
    /// Chromium's rule: the first 16 bytes of SHA-256 over the DER public key, each hex digit
    /// shifted to the letters a-p.
    /// </summary>
    public static string DeriveExtensionId(string publicKeyBase64)
    {
        var hash = SHA256.HashData(Convert.FromBase64String(publicKeyBase64));
        return string.Create(32, hash, static (span, h) =>
        {
            for (var i = 0; i < 16; i++)
            {
                span[2 * i] = (char)('a' + (h[i] >> 4));
                span[(2 * i) + 1] = (char)('a' + (h[i] & 0xF));
            }
        });
    }
}
