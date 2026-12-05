using D3skPaste.Contracts;

namespace D3skPaste.Core.Formats;

/// <summary>The built-in formats; a null color in a format means the look of <see cref="FormatLook"/>.</summary>
public static class FormatDefaults
{
    /// <summary>Icon, linked key and summary, status.</summary>
    public static readonly JiraFormat Single = new(
        FormatKind.Single,
        [
            new FormatField(FieldIds.IssueType),
            new FormatField(FieldIds.Key),
            new FormatField(FieldIds.Summary),
            new FormatField(FieldIds.Status),
        ]);

    /// <summary>Every field, in the catalog's default column order.</summary>
    public static readonly JiraFormat List = new(
        FormatKind.List,
        [.. FieldIds.All.Select(id => new FormatField(id))]);

    public static readonly FormatSet Set = new(Single, List);
}

/// <summary>The built-in look and the resolution of a format's optional colors.</summary>
public static class FormatLook
{
    public const string Row = "#FFFFFF";
    public const string AlternateRow = "#FAFBFC";
    public const string Border = "#DFE1E6";
    public const string Padding = "8px 12px";
    public const string Text = "#172B4D";
    public const string Link = "#0052CC";
    public const string Header = "#DEEBFF";
    public const string HeaderText = "#172B4D";

    public const string ToDo = "#42526E";
    public const string InProgress = "#0052CC";
    public const string Done = "#006644";

    /// <summary>Color of a status by category; an unknown category keeps the text color.</summary>
    public static string StatusColor(StatusCategory category) => category switch
    {
        StatusCategory.ToDo => ToDo,
        StatusCategory.InProgress => InProgress,
        StatusCategory.Done => Done,
        _ => Text,
    };

    public static string HeaderOf(JiraFormat format) => format.HeaderColor ?? Header;

    public static string RowOf(JiraFormat format) => format.RowColor ?? Row;

    public static string AlternateRowOf(JiraFormat format) => format.AlternateRowColor ?? AlternateRow;

    /// <summary>The footer has no tabled color: it takes the text color.</summary>
    public static string FooterOf(JiraFormat format) => format.FooterColor ?? Text;
}
