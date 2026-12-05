using System.Net;
using System.Text;

namespace D3skPaste.App.Tests.Leaks;

/// <summary>
/// The forms a secret can take on the wire: as is, URL-encoded, and Base64 at each of the three byte
/// alignments (a Basic header holds it after "email:", so its Base64 is not the Base64 of the secret alone).
/// </summary>
internal sealed class MarkerScan(string marker)
{
    public IReadOnlyDictionary<string, string> Forms { get; } = Build(marker);

    /// <summary>The names of the forms found in the text; empty when it is clean.</summary>
    public IEnumerable<string> FindIn(string? text) =>
        string.IsNullOrEmpty(text)
            ? []
            : Forms.Where(f => text.Contains(f.Value, StringComparison.Ordinal)).Select(f => f.Key);

    private static Dictionary<string, string> Build(string secret)
    {
        var forms = new Dictionary<string, string>
        {
            ["plain"] = secret,
            ["url-encoded"] = Uri.EscapeDataString(secret),
            ["form-encoded"] = WebUtility.UrlEncode(secret),
        };
        for (var pad = 0; pad < 3; pad++)
        {
            // The first characters mix in the padding and the last ones the end of the data: keep the stable middle.
            var full = Convert.ToBase64String(Encoding.UTF8.GetBytes(new string('x', pad) + secret));
            var skip = new[] { 0, 2, 3 }[pad];
            forms["base64+" + pad] = full[skip..^4];
        }

        return forms;
    }
}
