using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Platform.Ipc;

namespace D3skPaste.NativeHost;

/// <summary>
/// One run: one request from the browser, relayed to the app, one answer back. Whatever happens, stdout
/// holds whole frames and nothing else; errors are typed answers, never a stack or a message of a library.
/// </summary>
internal static class HostRunner
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <returns>0 when an answer was given (an error answer included), 2 when the caller's origin was refused, 1 on an internal failure.</returns>
    public static async Task<int> RunAsync(string[] args, Stream stdin, Stream stdout, HostSettings settings, CancellationToken ct)
    {
        if (!HostArguments.IsAllowed(args, settings))
        {
            await TryWriteAsync(stdout, ErrorFrame(ErrorCode.ChannelRefused), ct).ConfigureAwait(false);
            return 2;
        }

        byte[] answer;
        var code = 0;
        try
        {
            var request = await StdioFraming.ReadAsync(stdin, Constants.MaxBrowserRequestBytes, ct).ConfigureAwait(false);
            answer = await RelayAsync(request, settings, ct).ConfigureAwait(false);
            if (answer.Length > Constants.MaxBrowserAnswerBytes)
            {
                answer = ErrorFrame(ErrorCode.MessageTooLarge);
            }
        }
        catch (AppException e)
        {
            answer = Frame(e.Error);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            answer = ErrorFrame(ErrorCode.Internal);
            code = 1;
        }

        await TryWriteAsync(stdout, answer, ct).ConfigureAwait(false);
        return code;
    }

    public static byte[] ErrorFrame(ErrorCode code) => Frame(AppErrors.Of(code));

    private static byte[] Frame(AppError error) =>
        JsonSerializer.SerializeToUtf8Bytes(new BridgeResponse(BridgeProtocol.Version, false, error), Web);

    /// <summary>Sends to the app; when nobody listens, starts the app and retries until it does or the wait is over.</summary>
    private static async Task<byte[]> RelayAsync(byte[] request, HostSettings settings, CancellationToken ct)
    {
        try
        {
            return await SendAsync(request, settings, ct).ConfigureAwait(false);
        }
        catch (AppException e) when (e.Error.Code == ErrorCode.AppNotRunning)
        {
            if (!settings.Launcher.TryStart())
            {
                throw;
            }
        }

        var deadline = DateTime.UtcNow + settings.WaitForApp;
        while (true)
        {
            await Task.Delay(settings.PollInterval, ct).ConfigureAwait(false);
            try
            {
                return await SendAsync(request, settings, ct).ConfigureAwait(false);
            }
            catch (AppException e) when (e.Error.Code == ErrorCode.AppNotRunning && DateTime.UtcNow < deadline)
            {
                // Still starting: ask again.
            }
        }
    }

    private static Task<byte[]> SendAsync(byte[] request, HostSettings settings, CancellationToken ct) =>
        LocalChannelClient.SendAsync(settings.ChannelName, request, settings.Limits, ct);

    private static async Task TryWriteAsync(Stream stdout, byte[] payload, CancellationToken ct)
    {
        try
        {
            await StdioFraming.WriteAsync(stdout, payload, ct).ConfigureAwait(false);
        }
        catch (IOException)
        {
            // The browser closed the pipe: nobody left to answer.
        }
    }
}
