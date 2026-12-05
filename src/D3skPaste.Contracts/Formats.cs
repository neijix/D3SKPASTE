using System.Text.Json.Serialization;

namespace D3skPaste.Contracts;

[JsonConverter(typeof(JsonStringEnumConverter<FormatKind>))]
public enum FormatKind
{
    /// <summary>One issue link.</summary>
    Single,

    /// <summary>A list of issues, a filter, a JQL result or a captured table.</summary>
    List,
}

/// <summary>Ids of the Jira fields a format can show; the catalog (labels) is row 8's.</summary>
public static class FieldIds
{
    public const string Priority = "priority";
    public const string IssueType = "issuetype";
    public const string Key = "key";
    public const string Summary = "summary";
    public const string Status = "status";
    public const string Assignee = "assignee";
    public const string Reporter = "reporter";
    public const string Updated = "updated";

    /// <summary>Every id, in the default column order.</summary>
    public static readonly IReadOnlyList<string> All =
        [Priority, IssueType, Key, Summary, Status, Assignee, Reporter, Updated];
}

/// <summary>One entry of the field catalog shown in settings.</summary>
public sealed record FieldDefinition(string Id, string Label);

/// <summary>One shown field. Colors are <c>#RRGGBB</c> or null (the format's look); empty text means none.</summary>
/// <param name="ColumnName">Header text of the column in a list; empty means the field's label.</param>
public sealed record FormatField(
    string Field,
    bool Bold = false,
    bool Italic = false,
    string? Color = null,
    string TextBefore = "",
    string TextAfter = "",
    string ColumnName = "");

/// <summary>
/// One format. Colors are <c>#RRGGBB</c> or null for the built-in look. The footer is the "N issues"
/// line of a list (ignored by a single link).
/// </summary>
public sealed record JiraFormat(
    FormatKind Kind,
    IReadOnlyList<FormatField> Fields,
    string? HeaderColor = null,
    string? FooterColor = null,
    string? RowColor = null,
    string? AlternateRowColor = null,
    bool Footer = true,
    bool Icons = true,
    bool StatusColors = true);

/// <summary>The two formats the app keeps: no named profiles.</summary>
public sealed record FormatSet(JiraFormat Single, JiraFormat List);
