namespace D3skPaste.Core.Seams;

/// <param name="Headers">Sent as given; may hold the Authorization header, which implementations never log.</param>
/// <param name="Timeout">The whole request; <see cref="Constants.JiraRequestTimeout"/> for Jira.</param>
/// <param name="MaxResponseBytes">Reading stops over this size and the call throws <c>ResponseTooLarge</c>.</param>
public sealed record HttpRequest(
    HttpMethod Method,
    Uri Url,
    IReadOnlyDictionary<string, string> Headers,
    TimeSpan Timeout,
    long MaxResponseBytes)
{
    // The headers carry the credentials: keep them out of any formatted string.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Method = ").Append(Method).Append(", Url = ").Append(Url.GetLeftPart(UriPartial.Path));
        return true;
    }
}

/// <param name="Headers">Response headers, names case-insensitive.</param>
public sealed record HttpResponse(int Status, IReadOnlyDictionary<string, string> Headers, byte[] Body);

/// <summary>
/// HTTP for Jira. An implementation never follows a redirect (a 3xx comes back as is, so the caller
/// can refuse to send the token along), and throws <see cref="D3skPaste.Contracts.AppException"/>
/// (<c>ServerUnreachable</c> on timeout or connection failure, <c>ResponseTooLarge</c>) with no header in it.
/// </summary>
public interface IHttp
{
    Task<HttpResponse> SendAsync(HttpRequest request, CancellationToken cancellationToken);
}
