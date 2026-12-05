using System.Net;
using System.Net.Sockets;
using System.Text;

namespace D3skPaste.App.Tests.Composition;

/// <summary>A tiny loopback HTTP server for the HTTP adapter's tests: /redirect answers 302, /big a long body.</summary>
internal sealed class LoopbackServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();

    public LoopbackServer(int port)
    {
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        _ = Task.Run(LoopAsync);
    }

    public List<string> Requested { get; } = [];

    public string? LastAuthorization { get; private set; }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }

    private async Task LoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                await ServeAsync(client);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException or IOException)
        {
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
        var first = await reader.ReadLineAsync() ?? string.Empty;
        string? line;
        while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync()))
        {
            if (line.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase))
            {
                LastAuthorization = line["Authorization:".Length..].Trim();
            }
        }

        var path = first.Split(' ').ElementAtOrDefault(1) ?? "/";
        Requested.Add(path);
        var response = path == "/redirect"
            ? "HTTP/1.1 302 Found\r\nLocation: /elsewhere\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
            : $"HTTP/1.1 200 OK\r\nContent-Length: 200\r\nConnection: close\r\n\r\n{new string('x', 200)}";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response));
    }
}
