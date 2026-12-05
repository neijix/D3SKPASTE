using D3skPaste.Contracts;

namespace D3skPaste.Core.Input;

/// <summary>The server an input goes to, or the typed error that says why there is none.</summary>
public sealed record RouteResult(JiraServer? Server, AppError? Error)
{
    public bool Ok => Server is not null;
}

/// <summary>
/// Picks the configured server for an input. A full link matches by exact origin (scheme, host,
/// effective port) and whole-segment context path, the longest path winning. Bare JQL or a bare
/// key uses the server of the page it came from, else the default server.
/// </summary>
public static class ServerRouter
{
    /// <param name="linkUrl">The pasted or clicked link; null or not an absolute http(s) URL means a bare input.</param>
    /// <param name="pageUrl">The page the input came from, when there is one.</param>
    public static RouteResult Route(string? linkUrl, string? pageUrl, IReadOnlyList<JiraServer> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);

        if (TryParse(linkUrl, out var link))
        {
            var hit = Match(link, servers);
            return hit is null
                ? new RouteResult(null, AppErrors.Of(ErrorCode.UnknownServer, Origin(link)))
                : new RouteResult(hit, null);
        }

        if (TryParse(pageUrl, out var page) && Match(page, servers) is { } fromPage)
        {
            return new RouteResult(fromPage, null);
        }

        var fallback = servers.FirstOrDefault(s => s.IsDefault);
        return fallback is null
            ? new RouteResult(null, AppErrors.Of(ErrorCode.NoDefaultServer))
            : new RouteResult(fallback, null);
    }

    private static bool TryParse(string? text, out Uri uri)
    {
        if (Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var parsed)
            && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }

    private static string Origin(Uri uri) => $"{uri.Scheme}://{uri.Host}:{uri.Port}";

    private static JiraServer? Match(Uri url, IReadOnlyList<JiraServer> servers)
    {
        JiraServer? best = null;
        var bestLength = -1;
        var path = url.AbsolutePath.TrimEnd('/');

        foreach (var server in servers)
        {
            if (!TryParse(server.BaseUrl, out var baseUri)
                || Origin(baseUri) != Origin(url))
            {
                continue;
            }

            var basePath = baseUri.AbsolutePath.TrimEnd('/');
            var inside = basePath.Length == 0
                || path.Equals(basePath, StringComparison.Ordinal)
                || path.StartsWith(basePath + "/", StringComparison.Ordinal);
            if (inside && basePath.Length > bestLength)
            {
                best = server;
                bestLength = basePath.Length;
            }
        }

        return best;
    }
}
