using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;

namespace D3skPaste.App.Tests.Leaks;

/// <summary>A Jira that answers every search with ABC-1, every icon with a PNG and every myself with an account.</summary>
internal static class FakeJira
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    public static HttpResponse Honest(HttpRequest request)
    {
        var path = request.Url.AbsolutePath;
        return path switch
        {
            _ when path.EndsWith("/myself", StringComparison.Ordinal) => FakeHttp.Json(200, "{\"displayName\":\"Test User\"}"),
            _ when path.StartsWith("/icons/", StringComparison.Ordinal) => new HttpResponse(200, new Dictionary<string, string>(), Png),
            _ => FakeHttp.Json(200, SearchJson(request.Url.GetLeftPart(UriPartial.Authority), path.Contains("/api/3/", StringComparison.Ordinal))),
        };
    }

    public static HttpResponse Empty(bool cloud) =>
        FakeHttp.Json(200, cloud ? "{\"issues\":[],\"isLast\":true}" : "{\"issues\":[],\"total\":0}");

    private static string SearchJson(string baseUrl, bool cloud) =>
        "{\"issues\":[{\"key\":\"ABC-1\",\"fields\":{\"summary\":\"S\",\"issuetype\":{\"name\":\"Bug\",\"iconUrl\":\"" + baseUrl + "/icons/t.png\"},\"status\":{\"name\":\"Open\",\"statusCategory\":{\"key\":\"new\"}}}}]," +
        (cloud ? "\"isLast\":true}" : "\"total\":1}");
}
