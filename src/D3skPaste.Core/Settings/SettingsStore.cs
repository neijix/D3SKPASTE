using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Servers;

namespace D3skPaste.Core.Settings;

/// <summary>What the store keeps: the servers and the two formats. There is no token field.</summary>
public sealed record SettingsData(IReadOnlyList<JiraServer> Servers, FormatSet Formats);

/// <summary>
/// The settings file, loaded once and rewritten atomically (temp file, then replace) on every change.
/// A file that cannot be read gives the defaults and a <see cref="Notice"/>, and is renamed aside, never deleted.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly Lock _gate = new();
    private readonly TimeProvider _clock;
    private SettingsData _data;

    public SettingsStore(SettingsLocation location, TimeProvider? clock = null)
    {
        Location = location;
        _clock = clock ?? TimeProvider.System;
        (_data, Notice) = Load();
    }

    public SettingsLocation Location { get; }

    /// <summary>The current settings; defaults when nothing is stored or the file was corrupt.</summary>
    public SettingsData Data
    {
        get
        {
            lock (_gate)
            {
                return _data;
            }
        }
    }

    /// <summary>Set when the file could not be read: what happened and where the copy was kept; null otherwise.</summary>
    public string? Notice { get; }

    /// <summary>Validates, then writes. With no folder (<c>none</c>) the data is kept in memory only.</summary>
    public void Save(SettingsData data) => Update(_ => data);

    /// <summary>
    /// Reads, changes, validates and writes under the store's own gate, so two changes never lose each
    /// other's part. <paramref name="change"/> runs inside the gate (keep it short, no waiting); when it
    /// throws, or the result is invalid or cannot be written, nothing changes. Returns the stored data.
    /// </summary>
    public SettingsData Update(Func<SettingsData, SettingsData> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_gate)
        {
            var data = change(_data);
            var errors = Validate(data);
            if (errors.Count > 0)
            {
                throw new AppException(AppErrors.Of(ErrorCode.InvalidSettings) with { FieldErrors = errors });
            }

            if (Location.Folder is not null)
            {
                Write(Location.Folder, data);
            }

            _data = data;
            return data;
        }
    }

    private static List<FieldError> Validate(SettingsData data)
    {
        var errors = new List<FieldError>();
        if (data.Servers is null || data.Formats is null)
        {
            errors.Add(new FieldError("settings", "Servers and formats are required."));
            return errors;
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < data.Servers.Count; i++)
        {
            var s = data.Servers[i];
            if (s is null || string.IsNullOrWhiteSpace(s.Id) || ServerAddress.Normalize(s.BaseUrl) is null || !ids.Add(s.Id))
            {
                errors.Add(new FieldError($"servers[{i}]", "A server needs a unique id and an address."));
            }
        }

        Add(errors, "single", data.Formats.Single, FormatKind.Single);
        Add(errors, "list", data.Formats.List, FormatKind.List);
        return errors;
    }

    private static void Add(List<FieldError> errors, string prefix, JiraFormat? format, FormatKind kind)
    {
        if (format is null || format.Kind != kind)
        {
            errors.Add(new FieldError(prefix, "The format is missing or of the wrong kind."));
            return;
        }

        errors.AddRange(FormatValidator.Validate(format).Select(e => new FieldError($"{prefix}.{e.Path}", e.Message)));
    }

    private void Write(string folder, SettingsData data)
    {
        var target = Path.Combine(folder, SettingsLocation.FileName);
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(temp, JsonSerializer.Serialize(new Stored(1, data.Servers, data.Formats), Json));
            File.Move(temp, target, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            throw new AppException(ErrorCode.InvalidSettings, "The settings file could not be written; nothing was changed.");
        }
    }

    private (SettingsData Data, string? Notice) Load()
    {
        var defaults = new SettingsData([], FormatDefaults.Set);
        if (Location.Folder is null)
        {
            return (defaults, null);
        }

        var path = Path.Combine(Location.Folder, SettingsLocation.FileName);
        string text;
        try
        {
            if (!File.Exists(path))
            {
                return (defaults, null);
            }

            text = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return (defaults, $"The settings file {path} could not be read ({e.Message}); the defaults are used.");
        }

        var stored = Parse(text);
        if (stored is { Servers: not null, Formats: not null })
        {
            var data = new SettingsData(stored.Servers, stored.Formats);
            if (Validate(data).Count == 0)
            {
                return (data, null);
            }
        }

        return (defaults, KeepAside(path));
    }

    private static Stored? Parse(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<Stored>(text, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string KeepAside(string path)
    {
        var stamp = _clock.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'");
        for (var n = 0; ; n++)
        {
            var aside = Path.Combine(Path.GetDirectoryName(path)!, $"settings.corrupt-{stamp}{(n == 0 ? "" : "-" + n)}.json");
            if (File.Exists(aside))
            {
                continue;
            }

            try
            {
                File.Move(path, aside);
                return $"The settings file was not valid, so the defaults are used. The old file was kept as {Path.GetFileName(aside)} in {Path.GetDirectoryName(path)}.";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return $"The settings file {path} was not valid and could not be moved aside ({e.Message}); the defaults are used.";
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed record Stored(int Version, IReadOnlyList<JiraServer>? Servers, FormatSet? Formats);
}
