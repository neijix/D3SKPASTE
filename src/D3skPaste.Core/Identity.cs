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
    // Throwaway public keys (the private halves were discarded); tests/fixtures/identity holds them too.
    private const string InstalledKey =
        "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAyScQz9CLjPB5dZ+VlSYMY3RSmCzs0EjifPltKTBKD4nAZ5j6fjeAlR5u02ZPmdGjnPR4PngNggoQpvvNUbuBQZnUWQBNZHS9KE7k45atb9e9Ta2UcoxxgipEjz1nLMJeIrluMIDg4gbpHisCnLpa2mSHZF1oak9FL+VIV+T8VGJhV+o/kYdDza6vlVFG2ajIyZFlgmCbmlMaNYH4n4Ksic7eHx0c9jt3rZe5YT7HzjajFBngIyUx5hr8sqlEQ4OAOGBH+9EiiW4IzTc6Xr1MRKa06eJB6Oxj+Cks4XToZIIO3mF8vDpQeTpePH+dsR7eLSBbjwgMIaM9GBpXnxr1cwIDAQAB";

    private const string DevKey =
        "MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAr6PyfOqeyp97QbY/GScSWSRLbvlOSwk/9EfEklD+gllWJ6ZmNNBvNzoKZTiwozPRSXAmrWM+FnjnTUJkGrhu9WFHzhMXZlOWeRYKoExvlCJhO8If4bYHqTJaQmLhC7pzqDhKV0u4niXSSfEjCMpRcJw0uWJ1HKSoeOLbdmdErfXh0AmqJi1dHs6RlIhfBydoWne9P6iInwCGlEF3AnE8s6IW67yrJ9nlr6NZjr57xwTP9Ig/bkqqDW3w+xXzuFZRJZcqSKZy/yrUpZ4iec9S2Qw/epvDqYmx2OHxMEazLflGtRcETB2EqOxIkzCfWdc4G2pnAZBVmk7ocOUQq8NX2QIDAQAB";

    public static readonly Identity Installed = new(
        "installed", "d3skpaste", 4870, "io.d3skpaste.host", "D3SKPASTE", "d3skpaste_session", "D3SKPASTE", InstalledKey, true);

    public static readonly Identity Dev = new(
        "dev", "d3skpaste-dev", 4871, "io.d3skpaste.host.dev", "D3SKPASTE dev", "d3skpaste_dev_session", "D3SKPASTE-dev", DevKey, false);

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
        bool installed)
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

    /// <summary>The extension id derived from <see cref="ExtensionPublicKey"/>; the host's only allowed origin.</summary>
    public string ExtensionId { get; }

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
