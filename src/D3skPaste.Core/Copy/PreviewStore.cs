using D3skPaste.Contracts;

namespace D3skPaste.Core.Copy;

/// <summary>
/// A rendered result kept under an id for the formats page and its Copy button, with the <paramref name="Source"/> it
/// was rendered from; <paramref name="ServerName"/> is the server the resolve used, null for a captured table.
/// </summary>
public sealed record StoredPreview(string Id, RenderedResult Result, PreviewSource Source, string? ServerName = null);

/// <summary>
/// Previews kept in memory: at most <see cref="Constants.PreviewsKept"/>, the oldest dropped first, each gone after
/// <see cref="Constants.PreviewMaxAge"/>. An unknown, dropped or expired id is <see cref="ErrorCode.PreviewNotFound"/>.
/// </summary>
public sealed class PreviewStore(TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly List<(StoredPreview Item, DateTimeOffset At)> _items = [];

    public StoredPreview Add(RenderedResult result, PreviewSource source, string? serverName = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(source);
        var item = new StoredPreview(Guid.NewGuid().ToString("N"), result, source, serverName);
        lock (_gate)
        {
            DropExpired();
            _items.Add((item, _clock.GetUtcNow()));
            while (_items.Count > Constants.PreviewsKept)
            {
                _items.RemoveAt(0);
            }
        }

        return item;
    }

    public StoredPreview Get(string? id)
    {
        lock (_gate)
        {
            DropExpired();
            return _items.Select(i => i.Item).FirstOrDefault(i => i.Id == id)
                ?? throw new AppException(ErrorCode.PreviewNotFound);
        }
    }

    private void DropExpired()
    {
        var oldest = _clock.GetUtcNow() - Constants.PreviewMaxAge;
        _items.RemoveAll(i => i.At <= oldest);
    }
}
