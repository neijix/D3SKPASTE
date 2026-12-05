using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

namespace D3skPaste.Tests.Shared;

/// <summary>Records writes; fails like the real one when told to. Never touches the OS clipboard.</summary>
public sealed class FakeClipboard : IClipboard
{
    public List<ClipboardPayload> Writes { get; } = [];

    /// <summary>When set, every write throws it and the content stays unchanged.</summary>
    public AppException? Failure { get; set; }

    public ClipboardPayload? Current => Writes.Count == 0 ? null : Writes[^1];

    public Task WriteAsync(ClipboardPayload payload, CancellationToken cancellationToken)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Writes.Add(payload);
        return Task.CompletedTask;
    }
}

public sealed class InMemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _entries = [];

    public AppException? Failure { get; set; }

    public IReadOnlyDictionary<string, string> Entries => _entries;

    public string? Read(string name)
    {
        Fail();
        return _entries.GetValueOrDefault(name);
    }

    public void Write(string name, string secret)
    {
        Fail();
        _entries[name] = secret;
    }

    public void Delete(string name)
    {
        Fail();
        _entries.Remove(name);
    }

    private void Fail()
    {
        if (Failure is not null)
        {
            throw Failure;
        }
    }
}

/// <summary>Scripted HTTP: answers by a handler (default 404) and keeps every request it saw.</summary>
public sealed class FakeHttp : IHttp
{
    public List<HttpRequest> Requests { get; } = [];

    public Func<HttpRequest, HttpResponse> Handler { get; set; } = _ => Json(404, "{}");

    public static HttpResponse Json(int status, string body, IReadOnlyDictionary<string, string>? headers = null) =>
        new(status, headers ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Content-Type"] = "application/json" },
            System.Text.Encoding.UTF8.GetBytes(body));

    public Task<HttpResponse> SendAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Handler(request));
    }
}

public sealed class FakePageOpener : IPageOpener
{
    public List<Uri> Opened { get; } = [];

    public void Open(Uri url) => Opened.Add(url);
}

public sealed class FakeAutostart : IAutostart
{
    public AutostartState State { get; set; } = AutostartState.Off;

    public AutostartState GetState() => State;

    public void SetEnabled(bool enabled) => State = enabled ? AutostartState.On : AutostartState.Off;
}
