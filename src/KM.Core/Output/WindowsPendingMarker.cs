// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace KM.Core.Output;

[SupportedOSPlatform("windows")]
internal static class WindowsPendingMarker
{
    // Older versions could fail their owner check between CreateNew and the first
    // write. Never adopt the group-owned file or use it as proof of ownership.
    internal static void DiscardFailedCreation(string directory, string path, SecurityIdentifier user)
    {
        if (new FileInfo(path).Length != 0) return;
        var parent = new DirectoryInfo(directory).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
        if (!parent.AreAccessRulesProtected
            || !HasOnlyUserRule(parent, user, inherited: false)) return;
        _ = WindowsMetadataOwner.IsGroup(parent, user);

        // Hold the same file exclusively from inspection through deletion. Any other
        // layout goes through the normal ownership checks without changing the file.
        const uint openExisting = 3, openReparsePoint = 0x00200000;
        using var handle = CreateFile(path, FileSystemRights.Read | FileSystemRights.Delete | FileSystemRights.Synchronize,
            FileShare.None, IntPtr.Zero, openExisting, openReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid || (File.GetAttributes(handle) & FileAttributes.ReparsePoint) != 0) return;
        using var stream = new FileStream(handle, FileAccess.Read);
        var acl = stream.GetAccessControl();
        if (acl.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner
            || !WindowsMetadataOwner.IsGroup(owner)
            || acl.AreAccessRulesProtected || !HasOnlyUserRule(acl, user, inherited: true)
            || stream.Length != 0 || !HasSingleDataStream(handle)) return;

        const int fileDispositionInfo = 4;
        int delete = 1;
        if (!SetFileInformationByHandle(handle, fileDispositionInfo, ref delete, sizeof(int)))
            throw new OutputMetadataSecurityException(OutputMetadataSecurityFailure.FilePermissionsUnavailable);
    }

    private static bool HasOnlyUserRule(FileSystemSecurity acl, SecurityIdentifier user, bool inherited)
    {
        var rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier));
        return rules.Count == 1 && rules[0] is FileSystemAccessRule rule
            && rule.IdentityReference == user && rule.IsInherited == inherited
            && rule.AccessControlType == AccessControlType.Allow && rule.FileSystemRights == FileSystemRights.FullControl
            && rule.PropagationFlags == PropagationFlags.None
            && rule.InheritanceFlags == (inherited ? InheritanceFlags.None : InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit);
    }

    internal static bool HasSingleDataStream(SafeFileHandle handle)
    {
        const int fileStandardInfo = 1, fileStreamInfo = 7;
        var info = new byte[64];
        // FILE_STANDARD_INFO.NumberOfLinks follows AllocationSize and EndOfFile.
        if (!GetFileInformationByHandleEx(handle, fileStandardInfo, info, info.Length)
            || BitConverter.ToUInt32(info, 16) != 1) return false;

        // FILE_STREAM_INFO must contain only the unnamed data stream. A larger
        // result or an unsupported query is also grounds to leave the file alone.
        var name = MemoryMarshal.AsBytes("::$DATA".AsSpan());
        return GetFileInformationByHandleEx(handle, fileStreamInfo, info, info.Length)
            && BitConverter.ToUInt32(info, 0) == 0 && BitConverter.ToUInt32(info, 4) == name.Length
            && info.AsSpan(24, name.Length).SequenceEqual(name);
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, FileSystemRights access, FileShare share,
        IntPtr securityAttributes, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int type, [Out] byte[] buffer, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int type, ref int value, int size);
}
