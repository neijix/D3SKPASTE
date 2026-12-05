using D3skPaste.Contracts;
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

    /// <summary>Renders and keeps the result under an id; the clipboard is not touched.</summary>
    public async Task<StoredPreview> PreviewAsync(CopyRequest request, CancellationToken cancellationToken)
    {
        var (result, used) = await ResolveWithServerAsync(request, cancellationToken).ConfigureAwait(false);
        return previews.Add(result, used?.Name);
    }

    public StoredPreview GetPreview(string? id) => previews.Get(id);

    /// <summary>Writes a kept preview, the very result the page showed.</summary>
    public async Task<RenderedResult> CopyPreviewAsync(string? id, CancellationToken cancellationToken)
    {
        var result = previews.Get(id).Result;
        await WriteAsync(result, cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<RenderedResult> ResolveAsync(CopyRequest request, CancellationToken cancellationToken) =>
        (await ResolveWithServerAsync(request, cancellationToken).ConfigureAwait(false)).Result;

    // The server is the one the route chose (null for a captured table), so a preview names the server that answered.
    private async Task<(RenderedResult Result, JiraServer? Server)> ResolveWithServerAsync(CopyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var formats = settings.Data.Formats;
        if (!string.IsNullOrWhiteSpace(request.Text))
        {
            var input = Recognizer.Recognize(request.Text);
            var route = ServerRouter.Route(input.SourceUrl, request.PageUrl, settings.Data.Servers);
            var found = route.Server ?? throw new AppException(route.Error!);
            return (await RenderInputAsync(input, found, formats, cancellationToken).ConfigureAwait(false), found);
        }

        return request.Table is { } table
            ? (TableRenderer.Render(table, formats.List), null)
            : throw new AppException(ErrorCode.NothingToCopy);
    }

    private Task WriteAsync(RenderedResult result, CancellationToken cancellationToken) =>
        clipboard.WriteAsync(new ClipboardPayload(result.Html, result.Text), cancellationToken);

    private async Task<RenderedResult> RenderInputAsync(RecognizedInput input, JiraServer jira, FormatSet formats, CancellationToken cancellationToken)
    {
        var found = await SearchAsync(input, jira, cancellationToken).ConfigureAwait(false);
        if (input.Kind != InputKind.Issue)
        {
            var urls = WantsIcons(formats.List) ? found.Issues.Select(i => i.IssueTypeIconUrl) : [];
            return ListRenderer.Render(found, jira, input.Jql, formats.List, await FetchIconsAsync(jira, urls, cancellationToken).ConfigureAwait(false));
        }

        var issue = found.Issues.FirstOrDefault() ?? throw new AppException(ErrorCode.NotFound);
        var wanted = WantsIcons(formats.Single) ? [issue.IssueTypeIconUrl] : Array.Empty<string?>();
        var fetched = await FetchIconsAsync(jira, wanted, cancellationToken).ConfigureAwait(false);
        var icon = issue.IssueTypeIconUrl is { } url ? fetched.GetValueOrDefault(url) : null;
        return SingleRenderer.Render(issue, formats.Single, icon);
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
