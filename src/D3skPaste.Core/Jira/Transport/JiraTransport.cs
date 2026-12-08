using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

namespace D3skPaste.Core.Jira.Transport;

/// <summary>
/// One GET to a configured Jira server, with the stored token. The token goes only to the server's own
/// origin and path, a redirect is never followed, and no error built here holds the token.
/// </summary>
public sealed partial class JiraTransport(IHttp http, ISecretStore secrets)
{
    private const int MaxMessageChars = 300;

    /// <param name="relativeUrl">Path and query below the server's base URL, starting with a single "/".</param>
    public async Task<JsonDocument> GetJsonAsync(JiraServer server, string relativeUrl, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        var url = BuildUrl(server, relativeUrl);
        var token = secrets.Read(server.Id);
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new AppException(ErrorCode.TokenRefused, "no token is stored for this server");
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Authorization"] = AuthorizationValue(server, token),
            ["Accept"] = "application/json",
        };
        var request = new HttpRequest(HttpMethod.Get, url, headers, Constants.JiraRequestTimeout, Constants.JiraMaxAnswerBytes);

        var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return Interpret(response, token, headers["Authorization"]);
    }

    private static Uri BuildUrl(JiraServer server, string relativeUrl)
    {
        if (!Uri.TryCreate(server.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            throw new AppException(ErrorCode.InvalidSettings, "the server address is not a valid URL");
        }

        if (baseUri.Scheme == Uri.UriSchemeHttp)
        {
            if (!server.AllowHttp)
            {
                throw new AppException(ErrorCode.HttpNotAllowed);
            }
        }
        else if (baseUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new AppException(ErrorCode.InvalidSettings, "the server address must start with https://");
        }

        if (string.IsNullOrEmpty(relativeUrl) || relativeUrl[0] != '/' || relativeUrl.StartsWith("//", StringComparison.Ordinal)
            || relativeUrl.Contains('\\', StringComparison.Ordinal))
        {
            throw new AppException(ErrorCode.InvalidInput, "the request path is not below the server");
        }

        var basePath = baseUri.AbsolutePath.TrimEnd('/');
        var url = new Uri(baseUri.GetLeftPart(UriPartial.Authority) + basePath + relativeUrl);
        var prefix = basePath + "/";
        if (url.Port != baseUri.Port
            || !string.Equals(url.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase)
            || url.Scheme != baseUri.Scheme || !url.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new AppException(ErrorCode.InvalidInput, "the request path is not below the server");
        }

        return url;
    }

    internal static string AuthorizationValue(JiraServer server, string token)
    {
        if (server.Kind == ServerKind.Server)
        {
            return "Bearer " + token;
        }

        if (string.IsNullOrWhiteSpace(server.Email))
        {
            throw new AppException(ErrorCode.TokenRefused, "no account email is set for this Cloud server");
        }

        return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(server.Email + ":" + token));
    }

    private static JsonDocument Interpret(HttpResponse response, string token, string authorization)
    {
        var status = response.Status;
        if (status is >= 200 and < 300)
        {
            return Parse(response.Body);
        }

        throw status switch
        {
            400 => new AppException(ErrorCode.InvalidJql, JiraMessage(response.Body, token, authorization)),
            401 or 403 => new AppException(ErrorCode.TokenRefused),
            404 => new AppException(ErrorCode.NotFound),
            >= 300 and < 400 => Redirected(response),
            _ => new AppException(ErrorCode.BadResponse, "the server answered " + status),
        };
    }

    // A sign-in gateway (Entra application proxy, Okta, ...) answers a token-only request with a redirect to its login
    // page. The target is matched against known sign-in hosts, never echoed: the message holds only fixed words.
    private static AppException Redirected(HttpResponse response)
    {
        var location = response.Headers.TryGetValue("Location", out var value) ? value : null;
        if (Uri.TryCreate(location, UriKind.Absolute, out var target) && IsSignInHost(target.Host))
        {
            var error = AppErrors.Of(ErrorCode.BadResponse, "the server sent the request to a company sign-in page (single sign-on)") with
            {
                Action = "This server is behind a sign-in gateway that a token cannot pass. Connect to the company network or VPN, "
                    + "or use the address that reaches Jira directly, then test again.",
            };
            return new AppException(error);
        }

        return new AppException(ErrorCode.BadResponse, "the server redirected the request, which is not followed");
    }

    private static bool IsSignInHost(string host) =>
        SignInHosts.Any(h => host.Equals(h, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] SignInHosts =
    [
        "login.microsoftonline.com", "login.microsoft.com", "login.windows.net", "okta.com", "oktapreview.com",
        "auth0.com", "onelogin.com", "pingone.com", "duosecurity.com", "accounts.google.com",
    ];

    private static JsonDocument Parse(byte[] body)
    {
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new AppException(ErrorCode.BadResponse, "the answer is not JSON");
        }
    }

    // Jira's own words: errorMessages first, then the values of errors; every form of the credentials is blanked out and the text cut.
    private static string? JiraMessage(byte[] body, string token, string authorization)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var parts = new List<string>();
            if (doc.RootElement.TryGetProperty("errorMessages", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                parts.AddRange(list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!));
            }

            if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                parts.AddRange(errors.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).Select(p => p.Value.GetString()!));
            }

            var text = string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
            text = Redact(text, token, authorization);
            return text.Length > MaxMessageChars ? text[..MaxMessageChars] + "..." : text;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // A server may echo what it was sent: the header, the raw token, or either encoded; a Base64 run holding the token
    // (at any of the three byte alignments, as the Basic payload has it after "email:") is blanked whole.
    private static string Redact(string text, string token, string authorization)
    {
        var forms = new[] { authorization, token, Uri.EscapeDataString(token), WebUtility.UrlEncode(token) };
        var pieces = new List<string>();
        for (var pad = 0; pad < 3; pad++)
        {
            var full = Convert.ToBase64String(Encoding.UTF8.GetBytes(new string('x', pad) + token));
            var skip = new[] { 0, 2, 3 }[pad];
            var middle = full.Length - skip - 4 >= 4 ? full[skip..^4] : full;
            pieces.Add(middle);
        }

        text = Base64Run().Replace(text, m => pieces.Any(p => m.Value.Contains(p, StringComparison.Ordinal)) ? "***" : m.Value);
        foreach (var form in forms.Where(f => !string.IsNullOrEmpty(f)).OrderByDescending(f => f.Length))
        {
            text = text.Replace(form, "***", StringComparison.Ordinal);
        }

        return text;
    }

    [GeneratedRegex("[A-Za-z0-9+/_-]{8,}={0,2}")]
    private static partial Regex Base64Run();
}
