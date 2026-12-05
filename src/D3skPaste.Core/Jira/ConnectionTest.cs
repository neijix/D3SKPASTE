using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Transport;

namespace D3skPaste.Core.Jira;

/// <summary>Outcome of one test: the signed-in account on success, else the typed error. No token is in either.</summary>
public sealed record ConnectionTestResult(bool Ok, string Message, string? Account, AppError? Error);

/// <summary>Asks the server who the stored token belongs to (<c>myself</c>) and words the result for the settings page.</summary>
public sealed class ConnectionTest(JiraTransport transport)
{
    public async Task<ConnectionTestResult> TestAsync(JiraServer server, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        var path = server.Kind == ServerKind.Cloud ? "/rest/api/3/myself" : "/rest/api/2/myself";
        try
        {
            using var doc = await transport.GetJsonAsync(server, path, cancellationToken).ConfigureAwait(false);
            var account = AccountName(doc.RootElement);
            return account is null
                ? Failed(AppErrors.Of(ErrorCode.BadResponse, "the answer does not name an account"))
                : new ConnectionTestResult(true, "Connected as " + account + ".", account, null);
        }
        catch (AppException ex)
        {
            return Failed(ex.Error);
        }
    }

    private static ConnectionTestResult Failed(AppError error) => new(false, error.Message, null, error);

    // Cloud and Server both give displayName; Server also gives name, Cloud emailAddress.
    private static string? AccountName(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var field in new[] { "displayName", "name", "emailAddress" })
        {
            if (root.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString()))
            {
                return value.GetString()!.Trim();
            }
        }

        return null;
    }
}
