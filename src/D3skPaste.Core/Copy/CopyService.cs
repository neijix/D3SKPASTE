using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Input;
using D3skPaste.Core.Jira.Cloud;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Jira.Server;
using D3skPaste.Core.Rendering;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;

namespace D3skPaste.Core.Copy;

/// <summary>What to copy: pasted or selected text, or a captured table; the text wins when both are given.</summary>
/// <param name="PageUrl">The page the request came from; routes bare JQL and bare keys.</param>
public sealed record CopyRequest(string? Text, CapturedTable? Table, string? PageUrl);

/// <summary>A kept preview's source rendered with a draft format.</summary>
public sealed record KeptRender(FormatKind Kind, RenderedResult Result);

/// <summary>
/// Resolves a request into one <see cref="RenderedResult"/> and either keeps it as a preview or writes it to the
/// clipboard. Preview and Copy share the result: a preview's Copy writes the stored object, never a second render.
/// Every typed error is thrown before the clipboard is touched.
/// </summary>
public sealed class CopyService(
    SettingsStore settings,
    CloudSearch cloud,
    ServerSearch server,
    IssueIconService icons,
    IClipboard clipboard,
    PreviewStore previews)
{
    /// <summary>Renders and writes the clipboard in one step.</summary>
    public async Task<RenderedResult> CopyAsync(CopyRequest request, CancellationToken cancellationToken)
    {
        var result = await ResolveAsync(request, cancellationToken).ConfigureAwait(false);
        await WriteAsync(result, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    /// Renders and keeps the result under an id, with the source it was rendered from; the clipboard is not touched.
    /// A preview fetches the issue-type icons it has whatever the saved format says, so a draft can turn them on.
    /// </summary>
    public async Task<StoredPreview> PreviewAsync(CopyRequest request, CancellationToken cancellationToken)
    {
        var (source, used) = await ResolveSourceAsync(request, allIcons: true, cancellationToken).ConfigureAwait(false);
        return previews.Add(source.Render(FormatOf(source)), source, used?.Name);
    }
    public StoredPreview GetPreview(string? id) => previews.Get(id);

    /// <summary>
    /// Renders a kept preview's source with a draft format: no I/O, the stored result is untouched. The source renders
    /// with its own renderer whatever the draft's kind, and the kind answered is the source's.
    /// </summary>
    public KeptRender RenderPreview(string? id, JiraFormat draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var source = previews.Get(id).Source;
        FormatValidator.RequireValid(draft);
        return new KeptRender(source.Kind, source.Render(draft));
    }

    /// <summary>Writes a kept preview, the very result the page showed.</summary>
    public async Task<RenderedResult> CopyPreviewAsync(string? id, CancellationToken cancellationToken)
    {
        var result = previews.Get(id).Result;
        await WriteAsync(result, cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<RenderedResult> ResolveAsync(CopyRequest request, CancellationToken cancellationToken)
    {
        var (source, _) = await ResolveSourceAsync(request, allIcons: false, cancellationToken).ConfigureAwait(false);
        return source.Render(FormatOf(source));
    }

    private JiraFormat FormatOf(PreviewSource source) =>
        source.Kind == FormatKind.Single ? settings.Data.Formats.Single : settings.Data.Formats.List;

    // The server is the one the route chose (null for a captured table), so a preview names the server that answered.
    private async Task<(PreviewSource Source, JiraServer? Server)> ResolveSourceAsync(CopyRequest request, bool allIcons, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!string.IsNullOrWhiteSpace(request.Text))
        {
            var input = Recognizer.Recognize(request.Text);
            var route = ServerRouter.Route(input.SourceUrl, request.PageUrl, settings.Data.Servers);
            var found = route.Server ?? throw new AppException(route.Error!);
            return (await BuildSourceAsync(input, found, allIcons, cancellationToken).ConfigureAwait(false), found);
        }

        return request.Table is { } table
            ? (new TablePreviewSource(table), null)
            : throw new AppException(ErrorCode.NothingToCopy);
    }
    private Task WriteAsync(RenderedResult result, CancellationToken cancellationToken) =>
        clipboard.WriteAsync(new ClipboardPayload(result.Html, result.Text), cancellationToken);

    private async Task<PreviewSource> BuildSourceAsync(RecognizedInput input, JiraServer jira, bool allIcons, CancellationToken cancellationToken)
    {
        var formats = settings.Data.Formats;
        var found = await SearchAsync(input, jira, cancellationToken).ConfigureAwait(false);
        if (input.Kind != InputKind.Issue)
        {
            var urls = allIcons || WantsIcons(formats.List) ? found.Issues.Select(i => i.IssueTypeIconUrl) : [];
            return new SearchPreviewSource(found, jira, input.Jql, await FetchIconsAsync(jira, urls, cancellationToken).ConfigureAwait(false));
        }

        var issue = found.Issues.FirstOrDefault() ?? throw new AppException(ErrorCode.NotFound);
        var wanted = allIcons || WantsIcons(formats.Single) ? [issue.IssueTypeIconUrl] : Array.Empty<string?>();
        var fetched = await FetchIconsAsync(jira, wanted, cancellationToken).ConfigureAwait(false);
        return new IssuePreviewSource(issue, issue.IssueTypeIconUrl is { } url ? fetched.GetValueOrDefault(url) : null);
    }
    // The search the app builds itself (key = KEY) cannot be invalid JQL: Jira's 400 there means the key is unknown or hidden.
    private async Task<SearchResult> SearchAsync(RecognizedInput input, JiraServer jira, CancellationToken cancellationToken)
    {
        try
        {
            return jira.Kind == ServerKind.Cloud
                ? await cloud.SearchAsync(jira, input.Jql, cancellationToken).ConfigureAwait(false)
                : await server.SearchAsync(jira, input.Jql, cancellationToken).ConfigureAwait(false);
        }
        catch (AppException e) when (input.Kind == InputKind.Issue && e.Error.Code == ErrorCode.InvalidJql)
        {
            throw new AppException(ErrorCode.NotFound);
        }
    }

    private static bool WantsIcons(JiraFormat format) =>
        format.Icons && format.Fields.Any(f => f.Field == FieldIds.IssueType);

    // One fetch per distinct URL; an icon that cannot be had is left out and the type shows as text.
    private async Task<Dictionary<string, IssueIcon>> FetchIconsAsync(JiraServer jira, IEnumerable<string?> urls, CancellationToken cancellationToken)
    {
        var fetched = new Dictionary<string, IssueIcon>(StringComparer.Ordinal);
        foreach (var url in urls.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct(StringComparer.Ordinal))
        {
            try
            {
                if (await icons.GetAsync(jira, url, cancellationToken).ConfigureAwait(false) is { } icon)
                {
                    fetched[url!] = icon;
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
            }
        }

        return fetched;
    }
}
