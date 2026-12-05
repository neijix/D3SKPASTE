using System.Globalization;
using D3skPaste.Contracts;

namespace D3skPaste.Core.Jira.Fields;

/// <summary>The fields a format can show, and the text of each for one issue.</summary>
public static class FieldCatalog
{
    /// <summary>What a missing value shows.</summary>
    public const string Missing = "-";

    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        [FieldIds.Priority] = "Priority",
        [FieldIds.IssueType] = "Issue type",
        [FieldIds.Key] = "Key",
        [FieldIds.Summary] = "Summary",
        [FieldIds.Status] = "Status",
        [FieldIds.Assignee] = "Assignee",
        [FieldIds.Reporter] = "Reporter",
        [FieldIds.Updated] = "Updated",
    };

    /// <summary>Every field, in the default column order.</summary>
    public static IReadOnlyList<FieldDefinition> All { get; } =
        [.. FieldIds.All.Select(id => new FieldDefinition(id, Labels[id]))];

    /// <summary>The label of a field; an unknown id is returned as is.</summary>
    public static string Label(string fieldId) => Labels.GetValueOrDefault(fieldId, fieldId);

    /// <summary>The plain text of one field of an issue, "-" when the issue has no value or the id is unknown.</summary>
    public static string Text(JiraIssue issue, string fieldId)
    {
        ArgumentNullException.ThrowIfNull(issue);
        return fieldId switch
        {
            FieldIds.Priority => Or(issue.Priority),
            FieldIds.IssueType => Or(issue.IssueType),
            FieldIds.Key => Or(issue.Key),
            FieldIds.Summary => Or(issue.Summary),
            FieldIds.Status => Or(issue.Status),
            FieldIds.Assignee => Or(issue.Assignee),
            FieldIds.Reporter => Or(issue.Reporter),
            FieldIds.Updated => issue.Updated is { } at
                ? at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : Missing,
            _ => Missing,
        };
    }

    private static string Or(string? value) => string.IsNullOrWhiteSpace(value) ? Missing : value;
}
