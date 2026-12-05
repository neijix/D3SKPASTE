namespace D3skPaste.Platform.Windows.Keychain;

/// <summary>The three Credential Manager calls the store needs; faked in fast tests.</summary>
internal interface ICredentialApi
{
    /// <summary>Win32 error code of a failure; 0 on success.</summary>
    int Write(string target, byte[] blob);

    /// <summary>Win32 error code (0 on success); <paramref name="blob"/> is set on success.</summary>
    int Read(string target, out byte[]? blob);

    int Delete(string target);
}
