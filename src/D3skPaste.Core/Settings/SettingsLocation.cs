namespace D3skPaste.Core.Settings;

/// <summary>Where the settings live. A null folder means "none": defaults only, nothing is ever written.</summary>
public sealed record SettingsLocation(string? Folder)
{
    public const string EnvironmentVariable = "D3SKPASTE_CONFIG_LOCAL";

    public const string FileName = "settings.json";

    private const string CheckoutMarker = "D3skPaste.slnx";

    /// <summary>
    /// The override first (<c>none</c> = defaults, nothing written); else a source run's checkout
    /// <c>config.local/</c>; else the per-user app-data folder, named by the identity so the two never share.
    /// </summary>
    public static SettingsLocation Resolve(Identity identity, Func<string, string?> environment, string? checkoutRoot, string appDataRoot)
    {
        var configured = environment(EnvironmentVariable)?.Trim();
        if (!string.IsNullOrEmpty(configured))
        {
            return new SettingsLocation(string.Equals(configured, "none", StringComparison.OrdinalIgnoreCase) ? null : configured);
        }

        if (identity.UsesCheckoutConfig && checkoutRoot is not null)
        {
            return new SettingsLocation(Path.Combine(checkoutRoot, "config.local"));
        }

        return new SettingsLocation(Path.Combine(appDataRoot, identity.KeychainPrefix));
    }

    /// <summary>The settings location of this process.</summary>
    public static SettingsLocation ForThisProcess() => Resolve(
        Identity.Current,
        Environment.GetEnvironmentVariable,
        FindCheckoutRoot(AppContext.BaseDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>The nearest parent holding the solution file, or null outside a checkout.</summary>
    public static string? FindCheckoutRoot(string startDirectory)
    {
        var dir = new DirectoryInfo(startDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, CheckoutMarker)))
        {
            dir = dir.Parent;
        }

        return dir?.FullName;
    }
}
