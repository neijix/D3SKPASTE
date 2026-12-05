using D3skPaste.Contracts;

namespace D3skPaste.Platform.Mac.Keychain;

/// <summary>The OSStatus values the store tells apart, and the one error they become.</summary>
internal static class MacKeychainStatus
{
    public const int Ok = 0;
    public const int ItemNotFound = -25300;
    public const int DuplicateItem = -25299;

    /// <summary>The typed error for a failed call; it names the operation and the code, never the secret.</summary>
    public static AppException Unavailable(string operation, int status) =>
        new(ErrorCode.SecretStoreUnavailable, $"{operation} failed (Security status {status}, {Describe(status)})");

    /// <summary>The typed error when the framework itself cannot be called.</summary>
    public static AppException Unavailable(string operation, Exception cause) =>
        new(ErrorCode.SecretStoreUnavailable, $"{operation} failed ({cause.GetType().Name})");

    private static string Describe(int status) => status switch
    {
        -128 => "cancelled by the user",
        -25291 => "no keychain available",
        -25293 => "authorization failed",
        -25295 => "keychain is read-only",
        -25308 => "keychain is locked or needs interaction",
        -34018 => "app is missing its keychain entitlement",
        _ => "unexpected",
    };
}
