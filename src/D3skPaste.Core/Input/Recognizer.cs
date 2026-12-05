using System.Text;
using System.Text.RegularExpressions;
using D3skPaste.Contracts;

namespace D3skPaste.Core.Input;

/// <summary>
/// Turns pasted or clicked text into a <see cref="RecognizedInput"/>: an issue or filter link, a link with a
/// JQL, bare JQL or a bare issue key. Anything else is refused with <see cref="ErrorCode.InvalidInput"/> and a
/// reason. Pure: it knows no server (see the router) and makes no call.
/// </summary>
public static partial class Recognizer
{
    public static RecognizedInput Recognize(string? text)
    {
        var input = Parse(text, out var reason);
        return input ?? throw new AppException(AppErrors.Of(ErrorCode.InvalidInput, reason));
    }

    public static bool TryRecognize(string? text, out RecognizedInput? input, out AppError? error)
    {
        input = Parse(text, out var reason);
        error = input is null ? AppErrors.Of(ErrorCode.InvalidInput, reason) : null;
        return input is not null;
    }

    private static RecognizedInput? Parse(string? text, out string? reason)
    {
        reason = null;
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            reason = "the text is empty";
            return null;
        }

        if (SchemePrefix().IsMatch(trimmed))
        {
            return ParseLink(trimmed, out reason);
        }

        if (IssueKeyPattern().IsMatch(trimmed))
        {
            return IssueInput(trimmed.ToUpperInvariant(), null);
        }

        if (LooksLikeJql(trimmed))
        {
            return new RecognizedInput(InputKind.Jql, trimmed, null, null, null);
        }

        reason = "a bare query needs a field and an operator, such as project = ABC";
        return null;
    }

    private static RecognizedInput? ParseLink(string link, out string? reason)
    {
        reason = null;
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !link.Contains("://", StringComparison.Ordinal))
        {
            reason = "only http and https links are accepted";
            return null;
        }

        if (link.Any(char.IsWhiteSpace))
        {
            reason = "a link is one piece without spaces";
            return null;
        }

        if (uri.UserInfo.Length > 0 || HasUserInfo(link))
        {
            reason = "the link carries a user name or password; remove it";
            return null;
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.UnescapeDataString).ToArray();
        var browse = Array.FindIndex(segments, s => s.Equals("browse", StringComparison.OrdinalIgnoreCase));
        if (browse >= 0 && browse + 1 < segments.Length && IssueKeyPattern().IsMatch(segments[browse + 1]))
        {
            return IssueInput(segments[browse + 1].ToUpperInvariant(), link);
        }

        if (segments.Length > 0 && segments[^1].Equals("issues", StringComparison.OrdinalIgnoreCase))
        {
            return ParseSearchLink(link, uri, out reason);
        }

        reason = "the link is not an issue (/browse/KEY) or a search (/issues/?filter= or ?jql=)";
        return null;
    }

    private static RecognizedInput? ParseSearchLink(string link, Uri uri, out string? reason)
    {
        reason = null;
        string? filter = null;
        string? jql = null;
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            var name = Decode(eq < 0 ? pair : pair[..eq]);
            var value = eq < 0 ? string.Empty : Decode(pair[(eq + 1)..]);
            if (name == "filter")
            {
                filter ??= value.Trim();
            }
            else if (name == "jql")
            {
                jql ??= value.Trim();
            }
        }

        if (filter is not null)
        {
            if (!FilterIdPattern().IsMatch(filter))
            {
                reason = "the filter id must be a number";
                return null;
            }

            return new RecognizedInput(InputKind.Filter, WithFilter(filter, jql), null, filter, link);
        }

        if (!string.IsNullOrEmpty(jql) && LooksLikeJql(jql))
        {
            return new RecognizedInput(InputKind.Jql, jql, null, null, link);
        }

        reason = string.IsNullOrEmpty(jql)
            ? "the link has neither a filter nor a jql"
            : "the jql in the link needs a field and an operator, such as project = ABC";
        return null;
    }

    private static RecognizedInput IssueInput(string key, string? link)
        => new(InputKind.Issue, $"key = {key}", key, null, link);

    /// <summary><c>filter = ID AND (jql)</c> with the jql's ORDER BY moved last; an ORDER BY alone follows the filter.</summary>
    private static string WithFilter(string filter, string? jql)
    {
        var head = $"filter = {filter}";
        if (string.IsNullOrWhiteSpace(jql))
        {
            return head;
        }

        var at = OrderByIndex(jql);
        var condition = (at < 0 ? jql : jql[..at]).Trim();
        var order = at < 0 ? string.Empty : jql[at..].Trim();
        var builder = new StringBuilder(head);
        if (condition.Length > 0)
        {
            builder.Append(" AND (").Append(condition).Append(')');
        }

        if (order.Length > 0)
        {
            builder.Append(' ').Append(order);
        }

        return builder.ToString();
    }

    /// <summary>Index of the first ORDER BY outside quotes, or -1.</summary>
    private static int OrderByIndex(string jql)
    {
        char quote = '\0';
        for (var i = 0; i < jql.Length; i++)
        {
            var c = jql[i];
            if (quote != '\0')
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (c is '"' or '\'')
            {
                quote = c;
            }
            else if ((i == 0 || !char.IsLetterOrDigit(jql[i - 1])) && OrderByAt(jql, i))
            {
                return i;
            }
        }

        return -1;
    }

    private static bool OrderByAt(string jql, int index)
        => OrderByPattern().Match(jql, index) is { Success: true } m && m.Index == index;

    private static bool LooksLikeJql(string text) => JqlStart().IsMatch(text);

    private static bool HasUserInfo(string link)
    {
        var afterScheme = link[(link.IndexOf("://", StringComparison.Ordinal) + 3)..];
        var authority = afterScheme.Split('/', '?', '#')[0];
        return authority.Contains('@', StringComparison.Ordinal);
    }

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]*:")]
    private static partial Regex SchemePrefix();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*-[0-9]+$")]
    private static partial Regex IssueKeyPattern();

    [GeneratedRegex(@"^[0-9]+$")]
    private static partial Regex FilterIdPattern();

    [GeneratedRegex(@"\Gorder\s+by\b", RegexOptions.IgnoreCase)]
    private static partial Regex OrderByPattern();

    // A field (word, cf[id] or quoted) then an operator; leading parentheses and NOT are skipped.
    [GeneratedRegex(
        @"^(?:\s|\()*(?:not\s+)?(?:\s|\()*(?:""[^""]+""|'[^']+'|[A-Za-z_][\w.]*(?:\[\d+\])?)\s*(?:!=|!~|<=|>=|=|~|<|>|(?:not\s+in|in|is\s+not|is|was\s+not\s+in|was\s+in|was\s+not|was|changed)\b)",
        RegexOptions.IgnoreCase)]
    private static partial Regex JqlStart();
}
