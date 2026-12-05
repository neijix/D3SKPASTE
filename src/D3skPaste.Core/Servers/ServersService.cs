using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;

namespace D3skPaste.Core.Servers;

/// <summary>
/// Add, edit, remove and choose the default server. The token goes to the keychain only. A change is all or
/// nothing: the keychain is written first, and when the settings file then fails the old token is put back.
/// A saved token belongs to the exact base URL it was saved for: another URL drops it and asks again.
/// </summary>
public sealed class ServersService(SettingsStore settings, ISecretStore secrets)
{
    private readonly Lock _gate = new();

    public IReadOnlyList<JiraServer> List() => settings.Data.Servers;

    /// <summary>Adds (null id) or edits a server and returns it as stored.</summary>
    public JiraServer Save(ServerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var token = string.IsNullOrWhiteSpace(input.Token) ? null : input.Token;
        lock (_gate)
        {
            JiraServer? saved = null;
            Change(data =>
            {
                var servers = data.Servers;
                var existing = input.Id is null ? null : servers.FirstOrDefault(s => s.Id == input.Id)
                    ?? throw new AppException(ErrorCode.UnknownServer);
                var url = Check(input, existing, servers, token);
                saved = new JiraServer(
                    existing?.Id ?? Guid.NewGuid().ToString("N"),
                    input.Name.Trim(),
                    input.Kind,
                    url,
                    input.Kind == ServerKind.Cloud ? input.Email!.Trim() : null,
                    input.AllowHttp,
                    input.IsDefault || servers.Count == 0);
                return (data with { Servers = Replace(servers, existing, saved) }, saved.Id, token, false);
            });
            return saved!;
        }
    }

    /// <summary>Removes the server and its token.</summary>
    public void Remove(string id)
    {
        lock (_gate)
        {
            Change(data =>
            {
                var server = data.Servers.FirstOrDefault(s => s.Id == id) ?? throw new AppException(ErrorCode.UnknownServer);
                return (data with { Servers = data.Servers.Where(s => s != server).ToList() }, id, null, true);
            });
        }
    }

    public void SetDefault(string id)
    {
        lock (_gate)
        {
            settings.Update(data =>
            {
                if (data.Servers.All(s => s.Id != id))
                {
                    throw new AppException(ErrorCode.UnknownServer);
                }

                return data with { Servers = data.Servers.Select(s => s with { IsDefault = s.Id == id }).ToList() };
            });
        }
    }

    /// <summary>
    /// The token to test or use for a request: the typed one, or the saved one when the request names a saved
    /// server whose saved address equals the requested one. Never a saved token for another address.
    /// </summary>
    public string ResolveToken(string? id, string baseUrl, string? typedToken)
    {
        if (!string.IsNullOrWhiteSpace(typedToken))
        {
            return typedToken;
        }

        lock (_gate)
        {
            var server = id is null ? null : settings.Data.Servers.FirstOrDefault(s => s.Id == id);
            if (server is null || !ServerAddress.Same(server.BaseUrl, baseUrl))
            {
                throw Again();
            }

            return secrets.Read(server.Id) ?? throw Again();
        }
    }

    private static AppException Again() => new(AppErrors.Of(
        ErrorCode.InvalidSettings,
        fieldErrors: [new FieldError("token", "The saved token does not belong to this address: enter the token again.")]));

    private static List<JiraServer> Replace(IReadOnlyList<JiraServer> servers, JiraServer? old, JiraServer saved)
    {
        var list = servers.Where(s => s != old).Select(s => saved.IsDefault ? s with { IsDefault = false } : s).ToList();
        var at = old is null ? list.Count : Math.Min(servers.ToList().IndexOf(old), list.Count);
        list.Insert(at, saved);
        return list;
    }

    private string Check(ServerInput input, JiraServer? existing, IReadOnlyList<JiraServer> servers, string? token)
    {
        var errors = ServerAddress.Check(input);
        if (token is null && (existing is null || !ServerAddress.Same(existing.BaseUrl, input.BaseUrl)))
        {
            errors.Add(new FieldError("token", existing is null ? "Enter the token." : "The address changed: enter the token again."));
        }

        if (errors.Count > 0)
        {
            throw new AppException(AppErrors.Of(ErrorCode.InvalidSettings, fieldErrors: errors));
        }

        var url = ServerAddress.Normalize(input.BaseUrl)!;
        return servers.Any(s => s.Id != existing?.Id && ServerAddress.Same(s.BaseUrl, url))
            ? throw new AppException(ErrorCode.DuplicateServer, url)
            : url;
    }

    // The change is computed from the data the store hands over, inside its gate, so a formats save at the
    // same time is never lost. Keychain first, last step of the callback (a failure there changes nothing);
    // when the file then fails, the old token is put back.
    private void Change(Func<SettingsData, (SettingsData Next, string Id, string? Token, bool DeleteToken)> change)
    {
        string? id = null;
        string? previous = null;
        var touched = false;
        try
        {
            settings.Update(data =>
            {
                var (next, targetId, token, deleteToken) = change(data);
                (id, previous) = (targetId, secrets.Read(targetId));
                if (deleteToken)
                {
                    touched = true;
                    secrets.Delete(targetId);
                }
                else if (token is not null)
                {
                    touched = true;
                    secrets.Write(targetId, token);
                }

                return next;
            });
        }
        catch
        {
            if (touched)
            {
                Restore(id!, previous);
            }

            throw;
        }
    }

    private void Restore(string id, string? previous)
    {
        try
        {
            if (previous is null)
            {
                secrets.Delete(id);
            }
            else
            {
                secrets.Write(id, previous);
            }
        }
        catch (AppException)
        {
        }
    }
}
