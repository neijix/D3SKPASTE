using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Settings;

namespace D3skPaste.Core.Bridge;

/// <summary>
/// The app's side of the extension bridge: bytes of one <see cref="BridgeRequest"/> in, bytes of one
/// <see cref="BridgeResponse"/> out (the shape of the local channel's handler). Version, action and payload are
/// checked first; <c>copy</c> and <c>openPreview</c> with a click go through <see cref="ClickDecision"/> and the
/// copy service, so a typed error leaves the clipboard unwritten. Pages are opened and the app is quit through
/// <see cref="IBridgeActions"/>. Nothing the page sent (selection, link, table) is ever put into an answer or
/// the log: failures are logged by error code or exception type only.
/// </summary>
public sealed class BridgeHandler(
    CopyService copy,
    SettingsStore settings,
    IBridgeActions actions,
    BridgeStatus status,
    Action<string>? log = null,
    TimeSpan? quitDelay = null)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task<byte[]> HandleAsync(byte[] request, CancellationToken ct)
    {
        try
        {
            return Answer(await DispatchAsync(request, ct).ConfigureAwait(false));
        }
        catch (AppException e)
        {
            log?.Invoke("bridge: refused " + e.Error.Code);
            return Answer(Fail(e.Error));
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log?.Invoke("bridge: failed " + e.GetType().Name);
            return Answer(Fail(AppErrors.Of(ErrorCode.Internal)));
        }
    }

    private async Task<BridgeResponse> DispatchAsync(byte[] request, CancellationToken ct)
    {
        var message = Parse(request);
        if (message.Version != BridgeProtocol.Version)
        {
            throw new AppException(ErrorCode.UnsupportedVersion);
        }

        switch (message.Action)
        {
            case BridgeActions.Status:
                return Ok() with { Status = status };
            case BridgeActions.Origins:
                return Ok() with { Origins = Origins() };
            case BridgeActions.Quit:
                _ = Task.Run(async () =>
                {
                    await Task.Delay(quitDelay ?? TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);
                    actions.Quit();
                });
                return Ok();
            case BridgeActions.Copy:
                var copied = await copy.CopyAsync(Decide(message.Click), ct).ConfigureAwait(false);
                return Ok() with { Shown = copied.Shown, CutNote = copied.CutNote };
            case BridgeActions.OpenPreview when message.Click is null:
                actions.OpenPreview(null);
                return Ok();
            case BridgeActions.OpenPreview:
                var stored = await copy.PreviewAsync(Decide(message.Click), ct).ConfigureAwait(false);
                actions.OpenPreview(stored.Id);
                return Ok() with { Shown = stored.Result.Shown, CutNote = stored.Result.CutNote };
            default:
                throw new AppException(ErrorCode.UnknownAction);
        }
    }

    private static BridgeRequest Parse(byte[] request)
    {
        if (request.Length > Constants.MaxBrowserRequestBytes)
        {
            throw new AppException(ErrorCode.MessageTooLarge);
        }

        try
        {
            return JsonSerializer.Deserialize<BridgeRequest>(request, Web) ?? throw new AppException(ErrorCode.MalformedMessage);
        }
        catch (JsonException)
        {
            throw new AppException(ErrorCode.MalformedMessage);
        }
    }

    private static CopyRequest Decide(BridgeClick? click)
    {
        var choice = ClickDecision.Decide(click ?? throw new AppException(ErrorCode.MalformedMessage));
        return choice.Request ?? throw new AppException(choice.Error!);
    }

    // Origins only: scheme, host and a non-default port. Never a path, name, email, token or any other setting.
    private List<string> Origins() =>
        settings.Data.Servers
            .Select(s => Uri.TryCreate(s.BaseUrl, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : null)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static BridgeResponse Ok() => new(BridgeProtocol.Version, true);

    private static BridgeResponse Fail(AppError error) => new(BridgeProtocol.Version, false, error);

    private static byte[] Answer(BridgeResponse response) => JsonSerializer.SerializeToUtf8Bytes(response, Web);
}
