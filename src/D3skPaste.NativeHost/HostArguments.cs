namespace D3skPaste.NativeHost;

/// <summary>
/// What a browser passes: the caller's origin and, on Windows, <c>--parent-window=&lt;handle&gt;</c>.
/// The origin must equal the identity's own extension origin, character for character.
/// </summary>
internal static class HostArguments
{
    private const string ParentWindow = "--parent-window=";

    public static bool IsAllowed(string[] args, HostSettings settings)
    {
        if (args.Length == 0 || !string.Equals(args[0], settings.AllowedOrigin, StringComparison.Ordinal))
        {
            return false;
        }

        return args.Length switch
        {
            1 => true,
            2 => settings.AllowParentWindow && IsParentWindow(args[1]),
            _ => false,
        };
    }

    private static bool IsParentWindow(string arg) =>
        arg.StartsWith(ParentWindow, StringComparison.Ordinal)
        && arg.Length > ParentWindow.Length
        && arg.Skip(ParentWindow.Length).All(char.IsAsciiDigit);
}
