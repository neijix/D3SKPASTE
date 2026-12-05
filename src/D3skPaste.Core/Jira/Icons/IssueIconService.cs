using System.Collections.Concurrent;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Jira.Icons;

/// <summary>An icon ready to embed: the type found by content, and the bytes as base64.</summary>
public sealed record IssueIcon(string MimeType, string Base64);

/// <summary>
/// Fetches an issue type's icon. The token goes only to the server's own origin (scheme, host and port
/// of its base URL), a redirect is never followed, and the bytes are accepted as PNG, GIF or JPEG by
/// their content up to <see cref="Constants.MaxImageBytes"/>. Anything else (SVG, another origin, a
/// failure) gives null and the caller shows the type's text. Results, failures included, are kept for
/// the run.
/// </summary>
public sealed class IssueIconService(IHttp http, ISecretStore secrets)
{
    private readonly ConcurrentDictionary<string, IssueIcon?> _cache = new(StringComparer.Ordinal);

    public async Task<IssueIcon?> GetAsync(JiraServer server, string? iconUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        var url = OwnOriginUrl(server, iconUrl);
        if (url is null)
        {
            return null;
        }

        var key = server.Id + "\n" + url.AbsoluteUri;
        if (_cache.TryGetValue(key, out var known))
        {
            return known;
        }

        var icon = await FetchAsync(server, url, cancellationToken).ConfigureAwait(false);
        _cache[key] = icon;
        return icon;
    }

    // Same scheme, host and port as the base URL, no credentials in the URL, plain http only with the opt-in.
    private static Uri? OwnOriginUrl(JiraServer server, string? iconUrl)
    {
        if (string.IsNullOrWhiteSpace(iconUrl)
            || !Uri.TryCreate(iconUrl, UriKind.Absolute, out var url)
            || !Uri.TryCreate(server.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            return null;
        }

        var schemeAllowed = baseUri.Scheme == Uri.UriSchemeHttps || (baseUri.Scheme == Uri.UriSchemeHttp && server.AllowHttp);
        var sameOrigin = url.Scheme == baseUri.Scheme && url.Port == baseUri.Port
            && string.Equals(url.IdnHost, baseUri.IdnHost, StringComparison.OrdinalIgnoreCase);
        return schemeAllowed && sameOrigin && string.IsNullOrEmpty(url.UserInfo) ? url : null;
    }

    private async Task<IssueIcon?> FetchAsync(JiraServer server, Uri url, CancellationToken cancellationToken)
    {
        try
        {
            var authorization = Authorization(server);
            if (authorization is null)
            {
                return null;
            }

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Authorization"] = authorization,
                ["Accept"] = "image/png, image/gif, image/jpeg",
            };
            var request = new HttpRequest(HttpMethod.Get, url, headers, Constants.JiraRequestTimeout, Constants.MaxImageBytes);
            var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.Status == 200 ? FromBytes(response.Body) : null;
        }
        catch (AppException)
        {
            return null;
        }
    }

    // The transport's own header builder; a Cloud server without an email throws, which the caller turns into null.
    private string? Authorization(JiraServer server)
    {
        var token = secrets.Read(server.Id);
        return string.IsNullOrWhiteSpace(token) ? null : JiraTransport.AuthorizationValue(server, token);
    }

    private static IssueIcon? FromBytes(byte[] body)
    {
        if (body.Length == 0 || body.Length > Constants.MaxImageBytes)
        {
            return null;
        }

        var mime = MimeByContent(body);
        return mime is null ? null : new IssueIcon(mime, Convert.ToBase64String(body));
    }

    private static string? MimeByContent(ReadOnlySpan<byte> b)
    {
        if (b.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (b.StartsWith("GIF87a"u8) || b.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }

        return b.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "image/jpeg" : null;
    }
}
