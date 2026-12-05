using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace D3skPaste.Platform.Windows.Clipboard;

/// <summary>The real Win32 calls. Not exercised by fast tests: it would write the user's clipboard.</summary>
public sealed class NativeClipboardApi : IClipboardApi
{
    private const uint GmemMoveable = 0x0002;

    public static uint RegisterHtmlFormat() => RegisterClipboardFormat("HTML Format");

    public nint Allocate(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var handle = GlobalAlloc(GmemMoveable, (nuint)data.Length);
        if (handle == 0)
        {
            return 0;
        }

        var target = GlobalLock(handle);
        if (target == 0)
        {
            GlobalFree(handle);
            return 0;
        }

        Marshal.Copy(data, 0, target, data.Length);
        GlobalUnlock(handle);
        return handle;
    }

    public void Free(nint handle) => GlobalFree(handle);

    public bool TryOpen() => OpenClipboard(0);

    public bool Empty() => EmptyClipboard();

    public bool SetData(uint format, nint handle) => SetClipboardData(format, handle) != 0;

    public void Close() => CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(nint newOwner);

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SetClipboardData(uint format, nint memory);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint RegisterClipboardFormat(string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GlobalAlloc(uint flags, nuint bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(nint memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GlobalFree(nint memory);
}
