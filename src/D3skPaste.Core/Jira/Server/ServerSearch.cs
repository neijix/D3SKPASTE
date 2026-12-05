using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Fields;
using D3skPaste.Core.Jira.Transport;

namespace D3skPaste.Core.Jira.Server;

/// <summary>
/// Search on a Server / Data Center instance: <c>/rest/api/2/search</c>, <c>startAt</c> paging, the server's
/// context path kept by the transport. At most <see cref="Constants.MaxIssuesPerList"/> issues are read; an
/// empty page ends the walk whatever <c>total</c> promises.
/// </summary>
public sealed class ServerSearch(JiraTransport transport)
{
    public async Task<SearchResult> SearchAsync(JiraServer server, string jql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(jql);
        if (server.Kind != ServerKind.Server)
        {
            throw new AppException(ErrorCode.InvalidInput, "this search is for Server / Data Center; the server is a Cloud one");
        }

        var issues = new List<JiraIssue>();
        int? total = null;
        while (issues.Count < Constants.MaxIssuesPerList)
        {
            var max = Math.Min(Constants.JiraPageSize, Constants.MaxIssuesPerList - issues.Count);
            var url = "/rest/api/2/search?jql=" + Uri.EscapeDataString(jql) + "&startAt=" + issues.Count
                + "&maxResults=" + max + "&fields=" + IssueReader.RequestedFields;
            using var doc = await transport.GetJsonAsync(server, url, cancellationToken).ConfigureAwait(false);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("issues", out var page) || page.ValueKind != JsonValueKind.Array)
            {
                throw new AppException(ErrorCode.BadResponse, "the answer is not a Server search result");
            }

            if (root.TryGetProperty("total", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out var n))
            {
                total ??= n;
            }

            var before = issues.Count;
            foreach (var item in page.EnumerateArray().Take(Constants.MaxIssuesPerList - before))
            {
                issues.Add(IssueReader.Read(item, server));
            }

            if (issues.Count == before || (total is { } known && issues.Count >= known))
            {
                break;
            }
        }

        var cut = total is { } all ? all > issues.Count : issues.Count >= Constants.MaxIssuesPerList;
        return new SearchResult(issues, total, cut);
    }
}
