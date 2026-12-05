using System.Globalization;
using System.Text.Json;
using D3skPaste.Contracts;

namespace D3skPaste.Core.Jira.Fields;

/// <summary>Reads one issue object of a search answer, Cloud (v3) or Server (v2), into a <see cref="JiraIssue"/>.</summary>
public static class IssueReader
{
    /// <summary>The <c>fields</c> query value both searches send; everything <see cref="Read"/> uses.</summary>
    public const string RequestedFields = "summary,issuetype,status,priority,assignee,reporter,updated";

    private static readonly string[] OffsetFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss.fffzzz",
        "yyyy-MM-dd'T'HH:mm:sszzz",
    ];

    public static JiraIssue Read(JsonElement issue, JiraServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (issue.ValueKind != JsonValueKind.Object)
        {
            throw new AppException(ErrorCode.BadResponse, "an issue of the answer is not an object");
        }

        var key = Text(issue, "key");
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new AppException(ErrorCode.BadResponse, "an issue of the answer has no key");
        }


        var baseUrl = server.BaseUrl.TrimEnd('/');
        issue.TryGetProperty("fields", out var fields);
        var type = Child(fields, "issuetype");
        var status = Child(fields, "status");
        var category = Child(status, "statusCategory");

        return new JiraIssue(
            key,
            $"{baseUrl}/browse/{Uri.EscapeDataString(key)}",
            Text(fields, "summary") ?? "",
            Text(type, "name") ?? "",
            OwnOrigin(Text(type, "iconUrl"), baseUrl),
            Text(status, "name") ?? "",
            CategoryOf(Text(category, "key")),
            Text(Child(fields, "priority"), "name"),
            Text(Child(fields, "assignee"), "displayName"),
            Text(Child(fields, "reporter"), "displayName"),
            ParseDate(Text(fields, "updated")));
    }

    private static JsonElement Child(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var child) ? child : default;

    private static string? Text(JsonElement parent, string name)
    {
        var value = Child(parent, name);
        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;
    }

    private static StatusCategory CategoryOf(string? key) => key switch
    {
        "new" => StatusCategory.ToDo,
        "indeterminate" => StatusCategory.InProgress,
        "done" => StatusCategory.Done,
        _ => StatusCategory.Unknown,
    };

    /// <summary>An icon is fetched with the token, so only the server's own origin is kept; a path is resolved on it.</summary>
    private static string? OwnOrigin(string? iconUrl, string baseUrl)
    {
        if (iconUrl is null || !Uri.TryCreate(baseUrl, UriKind.Absolute, out var origin))
        {
            return null;
        }

        if (!Uri.TryCreate(origin, iconUrl, out var icon) || icon.Scheme != origin.Scheme)
        {
            return null;
        }

        var same = string.Equals(icon.Host, origin.Host, StringComparison.OrdinalIgnoreCase) && icon.Port == origin.Port;
        return same && icon.UserInfo.Length == 0 ? icon.AbsoluteUri : null;
    }

    /// <summary>Jira writes offsets as <c>-0600</c>; both that and <c>-06:00</c> are read.</summary>
    private static DateTimeOffset? ParseDate(string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (text.Length > 5 && text[^5] is ('+' or '-') && text[^4..].All(char.IsAsciiDigit))
        {
            text = text[..^2] + ":" + text[^2..];
        }

        return DateTimeOffset.TryParseExact(text, OffsetFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var loose) ? loose : null;
    }
}
