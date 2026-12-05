using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Platform.Ipc;

namespace D3skPaste.App.Lifecycle;

/// <summary>What <c>--quit</c> reports.</summary>
public enum QuitResult
{
    /// <summary>The running app accepted the quit message.</summary>
    Quit,

    /// <summary>Nobody was running: nothing to quit.</summary>
    NotRunning,

    /// <summary>The channel or the app refused: another user's app, or an answer that was not ok.</summary>
    Refused,
}

/// <summary>The lifecycle messages over the local channel, in the bridge schema (row 67).</summary>
public static class LifecycleChannel
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>A second start: asks the running first instance to open the preview. False when none runs.</summary>
    public static async Task<bool> AskToOpenPreviewAsync(string channelName, CancellationToken ct = default)
    {
        try
        {
            return await SendAsync(channelName, BridgeActions.OpenPreview, ct).ConfigureAwait(false);
        }
        catch (AppException e) when (e.Error.Code is ErrorCode.AppNotRunning)
        {
            return false;
        }
    }

    /// <summary><c>--quit</c>: sends the quit message and tells what came of it.</summary>
    public static async Task<QuitResult> QuitAsync(string channelName, CancellationToken ct = default)
    {
        try
        {
            return await SendAsync(channelName, BridgeActions.Quit, ct).ConfigureAwait(false) ? QuitResult.Quit : QuitResult.Refused;
        }
        catch (AppException e) when (e.Error.Code is ErrorCode.AppNotRunning)
        {
            return QuitResult.NotRunning;
        }
        catch (AppException)
        {
            return QuitResult.Refused;
        }
    }

    /// <summary>
    /// The running app's side: <c>openPreview</c> without a click (a second start) opens an empty preview, with a click it goes to <paramref name="other"/>, <c>quit</c> answers, then calls
    /// <paramref name="quit"/> after <paramref name="quitDelay"/> so the answer is written first. Other actions go
    /// to <paramref name="other"/> (the bridge handler, row 25) or are refused as unknown.
    /// </summary>
    public static ChannelHandler Handler(PageLauncher launcher, Action quit, ChannelHandler? other = null, TimeSpan? quitDelay = null) =>
        async (request, ct) =>
        {
            BridgeRequest? message;
            try
            {
                message = JsonSerializer.Deserialize<BridgeRequest>(request, Web);
            }
            catch (JsonException)
            {
                message = null;
            }

            if (message is null)
            {
                return Answer(Fail(ErrorCode.MalformedMessage));
            }

            if (message.Version != BridgeProtocol.Version)
            {
                return Answer(Fail(ErrorCode.UnsupportedVersion));
            }

            switch (message.Action)
            {
                case BridgeActions.OpenPreview when message.Click is null:
                    launcher.OpenPreview();
                    return Answer(new BridgeResponse(BridgeProtocol.Version, true));
                case BridgeActions.Quit:
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(quitDelay ?? TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);
                        quit();
                    });
                    return Answer(new BridgeResponse(BridgeProtocol.Version, true));
                default:
                    return other is null ? Answer(Fail(ErrorCode.UnknownAction)) : await other(request, ct).ConfigureAwait(false);
            }
        };

    private static async Task<bool> SendAsync(string channelName, string action, CancellationToken ct)
    {
        var request = JsonSerializer.SerializeToUtf8Bytes(new BridgeRequest(BridgeProtocol.Version, action), Web);
        var answer = await LocalChannelClient.SendAsync(channelName, request, ct: ct).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<BridgeResponse>(answer, Web)?.Ok == true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static BridgeResponse Fail(ErrorCode code) => new(BridgeProtocol.Version, false, AppErrors.Of(code));

    private static byte[] Answer(BridgeResponse response) => JsonSerializer.SerializeToUtf8Bytes(response, Web);
}
