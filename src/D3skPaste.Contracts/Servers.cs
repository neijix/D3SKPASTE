using System.Text;
using System.Text.Json.Serialization;

namespace D3skPaste.Contracts;

/// <summary>Cloud: email + API token, search v3. Server (Server / Data Center): PAT bearer token, search v2.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ServerKind>))]
public enum ServerKind
{
    Cloud,
    Server,
}

/// <summary>A configured Jira server as stored and as returned by the API. It has no token field, ever.</summary>
/// <param name="Id">Stable id, also the secret store entry name.</param>
/// <param name="BaseUrl">Origin plus optional context path, no trailing slash (for example https://jira.example/jira).</param>
/// <param name="Email">Cloud only: the account the API token belongs to; null for Server.</param>
/// <param name="AllowHttp">Explicit per-server opt-in; without it only https is accepted.</param>
public sealed record JiraServer(
    string Id,
    string Name,
    ServerKind Kind,
    string BaseUrl,
    string? Email,
    bool AllowHttp,
    bool IsDefault);

/// <summary>
/// Add or edit request. The token is write-only: null or blank keeps the stored one (edit) and
/// nothing ever returns it. A null <paramref name="Id"/> adds a server.
/// </summary>
public sealed record ServerInput(
    string? Id,
    string Name,
    ServerKind Kind,
    string BaseUrl,
    string? Email,
    bool AllowHttp,
    bool IsDefault,
    string? Token)
{
    // The compiler-made ToString would print the token into any log line that formats the record.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id).Append(", Name = ").Append(Name).Append(", BaseUrl = ").Append(BaseUrl)
            .Append(", Token = ").Append(string.IsNullOrEmpty(Token) ? "(none)" : "(hidden)");
        return true;
    }
}
