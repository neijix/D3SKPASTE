namespace D3skPaste.Core;

/// <summary>Every limit and timing of the app, defined once; other rows read them from here.</summary>
public static class Constants
{
    private const int KiB = 1024;
    private const int MiB = 1024 * KiB;

    public static readonly TimeSpan JiraRequestTimeout = TimeSpan.FromSeconds(20);
    public const int JiraMaxAnswerBytes = 10 * MiB;
    public const int JiraPageSize = 100;

    /// <summary>Issues per list.</summary>
    public const int MaxIssuesPerList = 500;

    public const int MaxCapturedRows = 500;

    /// <summary>One request from the browser; the bridge fixtures carry the same number.</summary>
    public const int MaxBrowserRequestBytes = MiB;

    public const int MaxBrowserAnswerBytes = 256 * KiB;

    /// <summary>An icon or an image (PNG, GIF, JPEG).</summary>
    public const int MaxImageBytes = 64 * KiB;

    public const int PreviewsKept = 20;
    public static readonly TimeSpan PreviewMaxAge = TimeSpan.FromMinutes(30);

    public const int ChannelFrameMaxBytes = 2 * MiB;
    public static readonly TimeSpan ChannelRequestTimeout = TimeSpan.FromSeconds(60);

    public static readonly TimeSpan OneTimeTokenLife = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan SessionLife = TimeSpan.FromHours(12);

    /// <summary>How long the native host waits for a starting app.</summary>
    public static readonly TimeSpan HostWaitForApp = TimeSpan.FromSeconds(15);

    public const int ClipboardRetries = 10;
    public static readonly TimeSpan ClipboardRetryDelay = TimeSpan.FromMilliseconds(50);

    public static readonly TimeSpan InstallerWaitForAppQuit = TimeSpan.FromSeconds(30);

    /// <summary>Environment variable that overrides the settings folder ("none" = defaults, nothing written).</summary>
    public const string ConfigEnvironmentVariable = "D3SKPASTE_CONFIG_LOCAL";
}
