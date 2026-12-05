using System.Runtime.InteropServices;
using System.Text;

namespace D3skPaste.Platform.Mac.Clipboard;

/// <summary>
/// The general NSPasteboard, reached through the Objective-C runtime. Compiled on every OS, run only
/// on macOS (the module checks); its run-time behavior is proven by hand (AC16).
/// One NSPasteboardItem carries every type, so both formats land in one <c>writeObjects:</c> call;
/// the pasteboard is cleared only once the item is built, so a failure keeps the old content.
/// </summary>
internal sealed class ObjcPasteboard : IPasteboard
{
    private const string ObjcLib = "/usr/lib/libobjc.A.dylib";
    private const string AppKitLib = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const nuint Utf8Encoding = 4;

    public bool TryWrite(IReadOnlyList<PasteboardEntry> entries)
    {
        // AppKit registers NSPasteboard with the runtime; load it before looking classes up.
        NativeLibrary.Load(AppKitLib);
        var pool = Send(Send(Class("NSAutoreleasePool"), Sel("alloc")), Sel("init"));
        try
        {
            return WriteItem(entries);
        }
        finally
        {
            Send(pool, Sel("drain"));
        }
    }

    private static bool WriteItem(IReadOnlyList<PasteboardEntry> entries)
    {
        var item = Send(Send(Class("NSPasteboardItem"), Sel("alloc")), Sel("init"));
        if (item == 0)
        {
            return false;
        }

        try
        {
            foreach (var entry in entries)
            {
                if (!SetString(item, entry))
                {
                    return false;
                }
            }

            var pasteboard = Send(Class("NSPasteboard"), Sel("generalPasteboard"));
            if (pasteboard == 0)
            {
                return false;
            }

            var array = Send(Class("NSArray"), Sel("arrayWithObject:"), item);
            Send(pasteboard, Sel("clearContents"));
            return SendBool(pasteboard, Sel("writeObjects:"), array) != 0;
        }
        finally
        {
            Send(item, Sel("release"));
        }
    }

    private static bool SetString(nint item, PasteboardEntry entry)
    {
        var type = NewString(entry.Type);
        var value = NewString(entry.Value);
        try
        {
            return type != 0 && value != 0 && SendBool(item, Sel("setString:forType:"), value, type) != 0;
        }
        finally
        {
            Release(type);
            Release(value);
        }
    }

    private static nint NewString(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var allocated = Send(Class("NSString"), Sel("alloc"));
        return SendInit(allocated, Sel("initWithBytes:length:encoding:"), bytes, (nuint)bytes.Length, Utf8Encoding);
    }

    private static void Release(nint obj)
    {
        if (obj != 0)
        {
            Send(obj, Sel("release"));
        }
    }

    private static nint Class(string name) => objc_getClass(name);

    private static nint Sel(string name) => sel_registerName(name);

    [DllImport(ObjcLib)]
    private static extern nint objc_getClass(string name);

    [DllImport(ObjcLib)]
    private static extern nint sel_registerName(string name);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector, nint arg);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern byte SendBool(nint receiver, nint selector, nint arg);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern byte SendBool(nint receiver, nint selector, nint arg1, nint arg2);

    [DllImport(ObjcLib, EntryPoint = "objc_msgSend")]
    private static extern nint SendInit(nint receiver, nint selector, byte[] bytes, nuint length, nuint encoding);
}
