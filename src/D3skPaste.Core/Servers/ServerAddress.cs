using D3skPaste.Contracts;

namespace D3skPaste.Core.Servers;

/// <summary>The address of a server: normalized so that equal servers compare equal, and checked.</summary>
public static class ServerAddress
{
    /// <summary>
    /// The normalized base URL (lower-case scheme and host, no default port, no trailing slash), or null when
    /// the text is not an absolute http(s) address without user info, query or fragment.
    /// </summary>
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)
            || !Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0)
        {
            return null;
        }

        return uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant() + uri.AbsolutePath.TrimEnd('/');
    }

    /// <summary>The same server: same scheme, host, effective port and context path.</summary>
    public static bool Same(string? a, string? b)
    {
        var left = Normalize(a);
        return left is not null && left == Normalize(b);
    }

    /// <summary>Problems with a server request, empty when it is fine. A missing id means an add.</summary>
    public static List<FieldError> Check(ServerInput input)
    {
        var errors = new List<FieldError>();
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            errors.Add(new FieldError("name", "Give the server a name."));
        }

        var url = Normalize(input.BaseUrl);
        if (url is null)
        {
            errors.Add(new FieldError("baseUrl", "Enter the address, for example https://jira.example.com."));
        }
        else if (url.StartsWith("http:", StringComparison.Ordinal) && !input.AllowHttp)
        {
            errors.Add(new FieldError("baseUrl", "Plain http is not allowed. Use https, or allow http for this server."));
        }

        if (input.Kind == ServerKind.Cloud && string.IsNullOrWhiteSpace(input.Email))
        {
            errors.Add(new FieldError("email", "A Cloud server needs the account email."));
        }

        return errors;
    }
}
