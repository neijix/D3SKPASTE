using D3skPaste.Core;

namespace D3skPaste.Web.Endpoints;

/// <summary>
/// What the App API reports besides the seams: the running version, the identity and the folder that holds the
/// unpacked extension. The host (row 51) may register its own; without one <see cref="Default"/> is used.
/// </summary>
public sealed record AppFacts(string Version, Identity Identity, string ExtensionFolder)
{
    /// <summary>The version of this build and the <c>extension</c> folder beside the app.</summary>
    public static AppFacts Default { get; } = new(
        VersionOf(typeof(Identity).Assembly),
        Identity.Current,
        Path.Combine(AppContext.BaseDirectory, "extension"));

    private static string VersionOf(System.Reflection.Assembly assembly)
    {
        var text = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";
        var plus = text.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? text[..plus] : text;
    }
}
