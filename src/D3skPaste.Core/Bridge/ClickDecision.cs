using D3skPaste.Contracts;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Input;

namespace D3skPaste.Core.Bridge;

/// <summary>What a click means: a request to resolve, or the typed error that says why there is nothing.</summary>
public sealed record ClickChoice(CopyRequest? Request, AppError? Error);

/// <summary>
/// The app, not the extension, decides what a click means: a selection the recognizer knows, else a link it
/// knows, else the table. An unrecognized selection or link falls through. A table error is returned only when
/// nothing else is usable, so an ungranted frame or a too large table never hides a link or a selection; with
/// nothing at all the answer is "nothing to copy". Pure: it makes no call.
/// </summary>
public static class ClickDecision
{
    public static ClickChoice Decide(BridgeClick click)
    {
        ArgumentNullException.ThrowIfNull(click);
        foreach (var text in new[] { click.Selection, click.Link })
        {
            if (!string.IsNullOrWhiteSpace(text) && Recognizer.TryRecognize(text, out _, out _))
            {
                return new ClickChoice(new CopyRequest(text, null, click.PageUrl), null);
            }
        }

        if (click.Table is { } table)
        {
            return new ClickChoice(new CopyRequest(null, table, click.PageUrl), null);
        }

        return new ClickChoice(null, click.TableError is { } failure ? TableError(failure) : AppErrors.Of(ErrorCode.NothingToCopy));
    }

    // The frame's origin is page-supplied: it is named only when it is a plain http(s) origin, never as given.
    private static AppError TableError(BridgeTableError failure)
    {
        if (failure.Code is not (ErrorCode.FrameNotReadable or ErrorCode.TableTooLarge or ErrorCode.NoTable))
        {
            return AppErrors.Of(ErrorCode.MalformedMessage);
        }

        var origin = Uri.TryCreate(failure.Origin, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;
        return AppErrors.Of(failure.Code, origin);
    }
}
