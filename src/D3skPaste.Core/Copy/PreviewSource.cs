using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Rendering;

namespace D3skPaste.Core.Copy;

/// <summary>
/// What a kept preview was rendered from: the issues Jira answered (with their icons already fetched) or the captured
/// table. The formats page renders it again with a draft format; rendering does no I/O, so the same source and format
/// always give the same result.
/// </summary>
/// <param name="Kind">The format that applies: Single for one issue, List for a search or a captured table.</param>
public abstract record PreviewSource(FormatKind Kind)
{
    public abstract RenderedResult Render(JiraFormat format);
}

/// <summary>One issue, rendered with the Single format.</summary>
public sealed record IssuePreviewSource(JiraIssue Issue, IssueIcon? Icon) : PreviewSource(FormatKind.Single)
{
    public override RenderedResult Render(JiraFormat format) => SingleRenderer.Render(Issue, format, Icon);
}

/// <summary>A search result, rendered with the List format.</summary>
public sealed record SearchPreviewSource(SearchResult Found, JiraServer Server, string Jql, IReadOnlyDictionary<string, IssueIcon> Icons)
    : PreviewSource(FormatKind.List)
{
    public override RenderedResult Render(JiraFormat format) => ListRenderer.Render(Found, Server, Jql, format, Icons);
}

/// <summary>A table captured from a page, rendered with the List format.</summary>
public sealed record TablePreviewSource(CapturedTable Table) : PreviewSource(FormatKind.List)
{
    public override RenderedResult Render(JiraFormat format) => TableRenderer.Render(Table, format);
}
