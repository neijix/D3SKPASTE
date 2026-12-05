using System.Runtime.InteropServices;

namespace D3skPaste.Platform.Mac.Keychain;

/// <summary>
/// Security.framework's generic-password calls (the SecKeychain family: deprecated by Apple since
/// 10.10 but still shipped, and plain C types only). Compiled everywhere, run only on macOS; not
/// exercised by any test (no Mac for agent runs, AC16).
/// </summary>
internal sealed class MacKeychainNative : IMacKeychainNative
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public int Find(byte[] service, byte[] account, out byte[]? password)
    {
        password = null;
        var status = FindGenericPassword(service, account, out var length, out var data, out var item);
        if (status != MacKeychainStatus.Ok)
        {
            return status;
        }

        try
        {
            password = new byte[length];
            if (length > 0)
            {
                Marshal.Copy(data, password, 0, (int)length);
            }
        }
        finally
        {
            _ = SecKeychainItemFreeContent(IntPtr.Zero, data);
            ReleaseItem(item);
        }

        return MacKeychainStatus.Ok;
    }

    public int Add(byte[] service, byte[] account, byte[] password) =>
        SecKeychainAddGenericPassword(
            IntPtr.Zero, (uint)service.Length, service, (uint)account.Length, account, (uint)password.Length, password, IntPtr.Zero);

    public int Modify(byte[] service, byte[] account, byte[] password)
    {
        var status = FindGenericPassword(service, account, out _, out var data, out var item);
        if (status != MacKeychainStatus.Ok)
        {
            return status;
        }

        try
        {
            return SecKeychainItemModifyAttributesAndData(item, IntPtr.Zero, (uint)password.Length, password);
        }
        finally
        {
            _ = SecKeychainItemFreeContent(IntPtr.Zero, data);
            ReleaseItem(item);
        }
    }

    public int Delete(byte[] service, byte[] account)
    {
        var status = FindGenericPassword(service, account, out _, out var data, out var item);
        if (status != MacKeychainStatus.Ok)
        {
            return status;
        }

        try
        {
            return SecKeychainItemDelete(item);
        }
        finally
        {
            _ = SecKeychainItemFreeContent(IntPtr.Zero, data);
            ReleaseItem(item);
        }
    }

    private static int FindGenericPassword(byte[] service, byte[] account, out uint length, out IntPtr data, out IntPtr item) =>
        SecKeychainFindGenericPassword(
            IntPtr.Zero, (uint)service.Length, service, (uint)account.Length, account, out length, out data, out item);

    private static void ReleaseItem(IntPtr item)
    {
        if (item != IntPtr.Zero)
        {
            CFRelease(item);
        }
    }

    [DllImport(Security)]
    private static extern int SecKeychainFindGenericPassword(
        IntPtr keychainOrArray, uint serviceNameLength, byte[] serviceName, uint accountNameLength, byte[] accountName,
        out uint passwordLength, out IntPtr passwordData, out IntPtr itemRef);

    [DllImport(Security)]
    private static extern int SecKeychainAddGenericPassword(
        IntPtr keychain, uint serviceNameLength, byte[] serviceName, uint accountNameLength, byte[] accountName,
        uint passwordLength, byte[] passwordData, IntPtr itemRef);

    [DllImport(Security)]
    private static extern int SecKeychainItemModifyAttributesAndData(IntPtr itemRef, IntPtr attrList, uint length, byte[] data);

    [DllImport(Security)]
    private static extern int SecKeychainItemDelete(IntPtr itemRef);

    [DllImport(Security)]
    private static extern int SecKeychainItemFreeContent(IntPtr attrList, IntPtr data);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(IntPtr cf);
}
