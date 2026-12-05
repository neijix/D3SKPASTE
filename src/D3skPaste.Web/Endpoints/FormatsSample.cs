using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Rendering;

namespace D3skPaste.Web.Endpoints;

/// <summary>
/// The live sample of the formats page: a fixed made-up issue and list, rendered by the same
/// <see cref="SingleRenderer"/> and <see cref="ListRenderer"/> that Copy uses. No server, no network, no icons
/// (the issue type shows as text), so the sample is the same on every machine.
/// </summary>
public static class FormatsSample
{
    private const string BaseUrl = "https://example.atlassian.net";
    private const string Jql = "project = DEMO ORDER BY updated DESC";

    private static readonly JiraServer Server = new("sample", "Sample", ServerKind.Cloud, BaseUrl, "sample@example.com", false, true);

    private static readonly IReadOnlyList<JiraIssue> Issues =
    [
        Issue("DEMO-12", "Fix the login redirect", "Bug", "In Progress", StatusCategory.InProgress, "High", "Ada Sample", new(2026, 3, 2, 9, 30, 0, TimeSpan.Zero)),
        Issue("DEMO-7", "Write the release notes", "Task", "To Do", StatusCategory.ToDo, "Medium", null, new(2026, 2, 27, 14, 5, 0, TimeSpan.Zero)),
        Issue("DEMO-3", "Remove the old export", "Story", "Done", StatusCategory.Done, "Low", "Max Sample", new(2026, 2, 20, 8, 0, 0, TimeSpan.Zero)),
    ];

    /// <summary>Validates the format (bare field-error paths), then renders it with the renderer of its kind.</summary>
    public static RenderedResult Render(JiraFormat format)
    {
        var errors = FormatValidator.Validate(format);
        if (errors.Count > 0)
        {
            throw new AppException(AppErrors.Of(ErrorCode.InvalidSettings) with { FieldErrors = errors });
        }

        return format.Kind == FormatKind.Single
            ? SingleRenderer.Render(Issues[0], format)
            : ListRenderer.Render(new SearchResult(Issues, Issues.Count, false), Server, Jql, format);
    }

    private static JiraIssue Issue(
        string key, string summary, string type, string status, StatusCategory category, string priority, string? assignee, DateTimeOffset updated) =>
        new(key, $"{BaseUrl}/browse/{key}", summary, type, null, status, category, priority, assignee, "Ada Sample", updated);
}
