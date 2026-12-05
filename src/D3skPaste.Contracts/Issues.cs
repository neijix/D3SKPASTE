using System.Text.Json.Serialization;

namespace D3skPaste.Contracts;

[JsonConverter(typeof(JsonStringEnumConverter<StatusCategory>))]
public enum StatusCategory
{
    Unknown,
    ToDo,
    InProgress,
    Done,
}

/// <summary>One issue, read by either API. Missing values are null; "-" is a rendering concern.</summary>
/// <param name="Url">Browse link built from the server's own base URL.</param>
/// <param name="IssueTypeIconUrl">Absolute URL on the server's origin, or null.</param>
public sealed record JiraIssue(
    string Key,
    string Url,
    string Summary,
    string IssueType,
    string? IssueTypeIconUrl,
    string Status,
    StatusCategory StatusCategory,
    string? Priority,
    string? Assignee,
    string? Reporter,
    DateTimeOffset? Updated);

/// <summary>
/// The outcome of a search. <paramref name="Issues"/> holds at most the list cap;
/// <paramref name="Total"/> is known on Server only (Cloud search gives none);
/// <paramref name="Cut"/> says more existed than were read.
/// </summary>
public sealed record SearchResult(IReadOnlyList<JiraIssue> Issues, int? Total, bool Cut);

[JsonConverter(typeof(JsonStringEnumConverter<InputKind>))]
public enum InputKind
{
    /// <summary>An issue link or a bare key: <c>key = KEY</c>, shown with the single format.</summary>
    Issue,

    /// <summary>A filter link, possibly with a jql: shown with the list format.</summary>
    Filter,

    /// <summary>JQL, from a link or bare: shown with the list format.</summary>
    Jql,
}

/// <summary>What the recognizer made of pasted or clicked text.</summary>
/// <param name="Jql">The query to search with (<c>key = ABC-1</c>, <c>filter = 10</c>, <c>filter = 10 AND (jql)</c>, or the jql).</param>
/// <param name="IssueKey">Set when <paramref name="Kind"/> is Issue.</param>
/// <param name="FilterId">Set when the input names a filter.</param>
/// <param name="SourceUrl">The http(s) link it came from, for routing by origin and context path; null for bare JQL or a bare key.</param>
public sealed record RecognizedInput(
    InputKind Kind,
    string Jql,
    string? IssueKey,
    string? FilterId,
    string? SourceUrl);
