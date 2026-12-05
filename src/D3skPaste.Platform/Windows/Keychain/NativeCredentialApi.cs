using System.Runtime.InteropServices;

namespace D3skPaste.Platform.Windows.Keychain;

/// <summary>P/Invoke into advapi32 Credential Manager. Generic credentials, local-machine persistence.</summary>
internal sealed class NativeCredentialApi : ICredentialApi
{
    private const uint TypeGeneric = 1;
    private const uint PersistLocalMachine = 2;

    public int Write(string target, byte[] blob)
    {
        var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
        try
        {
            var credential = new Credential
            {
                Type = TypeGeneric,
                TargetName = target,
                CredentialBlobSize = (uint)blob.Length,
                CredentialBlob = handle.AddrOfPinnedObject(),
                Persist = PersistLocalMachine,
                UserName = Environment.UserName,
            };
            return CredWrite(ref credential, 0) ? 0 : Marshal.GetLastWin32Error();
        }
        finally
        {
            handle.Free();
        }
    }

    public int Read(string target, out byte[]? blob)
    {
        blob = null;
        if (!CredRead(target, TypeGeneric, 0, out var pointer))
        {
            return Marshal.GetLastWin32Error();
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            blob = new byte[credential.CredentialBlobSize];
            if (blob.Length > 0)
            {
                Marshal.Copy(credential.CredentialBlob, blob, 0, blob.Length);
            }

            return 0;
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public int Delete(string target) => CredDelete(target, TypeGeneric, 0) ? 0 : Marshal.GetLastWin32Error();

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll", SetLastError = false)]
    private static extern void CredFree(IntPtr buffer);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }
}
