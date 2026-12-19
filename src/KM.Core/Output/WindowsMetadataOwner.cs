// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace KM.Core.Output;

[SupportedOSPlatform("windows")]
internal static class WindowsMetadataOwner
{
    // Classification is independent of the groups enabled in this process's token.
    // Membership, even in Administrators, does not authenticate a document.
    internal static bool IsGroup(FileSystemSecurity security, SecurityIdentifier user)
    {
        var owner = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        OutputDiagnosticJournal.ObserveOwner(owner, user);
        if (owner == user) return false;
        if (owner is null || !IsGroup(owner))
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.OwnerMismatch);
        return true;
    }

    internal static bool IsGroup(SecurityIdentifier owner)
    {
        if (owner.IsWellKnown(WellKnownSidType.LocalSystemSid)
            || owner.IsWellKnown(WellKnownSidType.LocalServiceSid)
            || owner.IsWellKnown(WellKnownSidType.NetworkServiceSid)) return false;

        var sid = new byte[owner.BinaryLength];
        owner.GetBinaryForm(sid, 0);
        uint nameSize = 0, domainSize = 0;
        LookupAccountSid(null, sid, null, ref nameSize, null, ref domainSize, out _);
        if (nameSize is 0 or > 32768 || domainSize > 32768) return false;
        return LookupAccountSid(null, sid, new char[nameSize], ref nameSize, new char[domainSize], ref domainSize, out var type)
            && type is SidType.Group or SidType.Alias or SidType.WellKnownGroup;
    }

    private enum SidType { Group = 2, Alias = 4, WellKnownGroup = 5 }

    [DllImport("advapi32.dll", EntryPoint = "LookupAccountSidW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool LookupAccountSid(string? system, byte[] sid, [Out] char[]? name, ref uint nameSize,
        [Out] char[]? domain, ref uint domainSize, out SidType type);
}
