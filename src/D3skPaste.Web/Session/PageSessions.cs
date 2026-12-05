using System.Security.Cryptography;
using System.Text;
using D3skPaste.Core;

namespace D3skPaste.Web.Session;

/// <summary>
/// The page's sessions, in memory only. The tray issues a one-time token; the page exchanges it once for a
/// session (the cookie value) and a per-tab secret. A request is accepted only with a live session cookie and a
/// tab secret that belongs to that very session. Tokens, session ids and tab secrets are random 256-bit values
/// kept as SHA-256 digests, so a memory dump or a log line of the store reveals none of them.
/// </summary>
public sealed class PageSessions
{
    /// <summary>Bounds that keep a misbehaving local caller from growing the store.</summary>
    public const int MaxTokens = 16;

    public const int MaxSessions = 16;

    public const int MaxTabsPerSession = 64;

    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _tokens = [];
    private readonly Dictionary<string, Session> _sessions = [];
    private readonly TimeProvider _time;
    private readonly TimeSpan _tokenLife;
    private readonly TimeSpan _sessionLife;

    public PageSessions(int port, TimeProvider? time = null, TimeSpan? tokenLife = null, TimeSpan? sessionLife = null)
    {
        _time = time ?? TimeProvider.System;
        _tokenLife = tokenLife ?? Constants.OneTimeTokenLife;
        _sessionLife = sessionLife ?? Constants.SessionLife;
        Host = $"127.0.0.1:{port}";
        Origin = "http://" + Host;
    }

    /// <summary>The only <c>Host</c> accepted: the address the tray opens.</summary>
    public string Host { get; }

    /// <summary>The only <c>Origin</c> accepted.</summary>
    public string Origin { get; }

    /// <summary>A new single-use token for the page address fragment; valid for the one-time token life.</summary>
    public string IssueToken()
    {
        var token = Random();
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            Purge(now);
            while (_tokens.Count >= MaxTokens)
            {
                _tokens.Remove(_tokens.MinBy(t => t.Value).Key);
            }

            _tokens[Digest(token)] = now + _tokenLife;
        }

        return token;
    }

    /// <summary>
    /// Spends a token. With a live session cookie the new tab joins that session (older tabs keep working);
    /// otherwise a session starts. Null when the token is unknown, spent or expired.
    /// </summary>
    public Started? Exchange(string? token, string? liveSessionId)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        lock (_gate)
        {
            var now = _time.GetUtcNow();
            Purge(now);
            if (!_tokens.Remove(Digest(token)))
            {
                return null;
            }

            var tabSecret = Random();
            if (liveSessionId is not null && _sessions.TryGetValue(Digest(liveSessionId), out var session))
            {
                session.AddTab(Digest(tabSecret));
                return new Started(null, tabSecret, session.ExpiresAt);
            }

            while (_sessions.Count >= MaxSessions)
            {
                _sessions.Remove(_sessions.MinBy(s => s.Value.ExpiresAt).Key);
            }

            var id = Random();
            var created = new Session(now + _sessionLife);
            created.AddTab(Digest(tabSecret));
            _sessions[Digest(id)] = created;
            return new Started(id, tabSecret, created.ExpiresAt);
        }
    }

    /// <summary>The expiry of the session when the cookie value and the tab secret belong together and are live.</summary>
    public DateTimeOffset? Validate(string? sessionId, string? tabSecret)
    {
        if (string.IsNullOrEmpty(sessionId) || string.IsNullOrEmpty(tabSecret))
        {
            return null;
        }

        lock (_gate)
        {
            Purge(_time.GetUtcNow());
            return _sessions.TryGetValue(Digest(sessionId), out var session) && session.HasTab(Digest(tabSecret))
                ? session.ExpiresAt
                : null;
        }
    }

    /// <summary>Whether the cookie value names a live session (no tab secret needed: used by the exchange).</summary>
    public string? LiveSessionId(string? sessionId)
    {
        if (string.IsNullOrEmpty(sessionId))
        {
            return null;
        }

        lock (_gate)
        {
            Purge(_time.GetUtcNow());
            return _sessions.ContainsKey(Digest(sessionId)) ? sessionId : null;
        }
    }

    private void Purge(DateTimeOffset now)
    {
        foreach (var key in _tokens.Where(t => t.Value <= now).Select(t => t.Key).ToList())
        {
            _tokens.Remove(key);
        }

        foreach (var key in _sessions.Where(s => s.Value.ExpiresAt <= now).Select(s => s.Key).ToList())
        {
            _sessions.Remove(key);
        }
    }

    private static string Random() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>The result of an exchange. <c>SessionId</c> is null when the tab joined the caller's session.</summary>
    public sealed record Started(string? SessionId, string TabSecret, DateTimeOffset ExpiresAt)
    {
        public override string ToString() => $"Started {{ ExpiresAt = {ExpiresAt} }}";
    }

    private sealed class Session(DateTimeOffset expiresAt)
    {
        private readonly List<string> _tabs = [];

        public DateTimeOffset ExpiresAt { get; } = expiresAt;

        public void AddTab(string digest)
        {
            if (_tabs.Count >= MaxTabsPerSession)
            {
                _tabs.RemoveAt(0);
            }

            _tabs.Add(digest);
        }

        public bool HasTab(string digest) => _tabs.Contains(digest);
    }
}
