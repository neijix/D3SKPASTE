using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace D3skPaste.Platform.Ipc;

/// <summary>The access list of the pipe: full control for the current user, nothing for anyone else.</summary>
[SupportedOSPlatform("windows")]
internal static class PipeAcl
{
    public static PipeSecurity CurrentUserOnly(SecurityIdentifier user)
    {
        var security = new PipeSecurity();
        security.SetOwner(user);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }
}
