using System.Globalization;
using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Fields;
using D3skPaste.Core.Jira.Transport;

namespace D3skPaste.Core.Jira.Cloud;

/// <summary>
/// JQL search on Jira Cloud through <c>/rest/api/3/search/jql</c>, which pages by token and gives no total.
/// Stops at the list cap (then <see cref="SearchResult.Cut"/>), and ends on a missing or repeated page token or an empty page.
/// </summary>
public sealed class CloudSearch(JiraTransport transport)
{
    public async Task<SearchResult> SearchAsync(JiraServer server, string jql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        var issues = new List<JiraIssue>();
        var seenTokens = new HashSet<string>(StringComparer.Ordinal);
        string? token = null;
        var cut = false;

        while (true)
        {
            using var doc = await transport.GetJsonAsync(server, PageUrl(jql, token), cancellationToken).ConfigureAwait(false);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("issues", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                throw new AppException(ErrorCode.BadResponse, "the search answer has no list of issues");
            }

            foreach (var element in list.EnumerateArray())
            {
                if (issues.Count >= Constants.MaxIssuesPerList)
                {
                    cut = true;
                    break;
                }

                issues.Add(IssueReader.Read(element, server));
            }

            var next = NextToken(root);
            var emptyPage = list.GetArrayLength() == 0;
            if (cut)
            {
                break;
            }

            if (next is null || emptyPage)
            {
                // A token with nothing more to read is a partial result, never a silent one.
                cut = next is not null || ExplicitlyNotLast(root);
                break;
            }

            if (!seenTokens.Add(next))
            {
                cut = true;
                break;
            }

            if (issues.Count >= Constants.MaxIssuesPerList)
            {
                cut = true;
                break;
            }

            token = next;
        }

        return new SearchResult(issues, null, cut);
    }

    private static string PageUrl(string jql, string? token)
    {
        var url = "/rest/api/3/search/jql?jql=" + Uri.EscapeDataString(jql) + "&fields=" + IssueReader.RequestedFields
            + "&maxResults=" + Constants.JiraPageSize.ToString(CultureInfo.InvariantCulture);
        return token is null ? url : url + "&nextPageToken=" + Uri.EscapeDataString(token);
    }

    private static bool ExplicitlyNotLast(JsonElement root) =>
        root.TryGetProperty("isLast", out var last) && last.ValueKind == JsonValueKind.False;

    private static string? NextToken(JsonElement root)
    {
        if (root.TryGetProperty("isLast", out var last) && last.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        return root.TryGetProperty("nextPageToken", out var t) && t.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(t.GetString())
            ? t.GetString()
            : null;
    }
}
