using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;

namespace ZeroIchi.Models.IO;

internal static unsafe partial class FileMetadata
{
    private const int LinuxEnotsup = 95;
    private const int Enodata = 61;

    private const uint AclVersion = 2;
    private const int AclHeaderSize = 4;
    private const int AclEntrySize = 8;
    private const ushort AclOwningGroup = 0x04;
    private const ushort AclMask = 0x10;

    private const UnixFileMode PermissionBits =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    private const UnixFileMode GroupBits =
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute;

    // With an ACL the group bits of the mode are its mask, which can allow more than the owning group has.
    // The ACL is not copied, so those bits are narrowed unless the destination has an ACL for them to mask.
    private static UnixFileMode RestrictGroupToAcl(UnixFileMode mode, string sourcePath, string destinationPath)
    {
        if (!OperatingSystem.IsLinux()) return mode;

        var sourceAcl = ReadAccessAcl(sourcePath);
        if (sourceAcl is null || ReadAccessAcl(destinationPath) is not null) return mode;

        return mode & (~GroupBits | OwningGroupMode(sourceAcl));
    }

    private static byte[]? ReadAccessAcl(string path)
    {
        fixed (byte* name = "system.posix_acl_access"u8)
            return ReadValue(path, name, nullIfUnsupported: true);
    }

    internal static UnixFileMode OwningGroupMode(ReadOnlySpan<byte> acl)
    {
        if (acl.Length < AclHeaderSize || (acl.Length - AclHeaderSize) % AclEntrySize != 0
            || BinaryPrimitives.ReadUInt32LittleEndian(acl) != AclVersion)
            return UnixFileMode.None;

        int? group = null;
        var mask = 7;
        for (var offset = AclHeaderSize; offset < acl.Length; offset += AclEntrySize)
        {
            var tag = BinaryPrimitives.ReadUInt16LittleEndian(acl[offset..]);
            var permissions = BinaryPrimitives.ReadUInt16LittleEndian(acl[(offset + 2)..]);
            if (tag == AclOwningGroup) group = permissions;
            else if (tag == AclMask) mask = permissions;
        }

        return (UnixFileMode)(((group ?? 0) & mask & 7) << 3);
    }

    [LibraryImport("libc", EntryPoint = "listxattr", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial nint LinuxListXattr(string path, byte* nameBuffer, nuint size);

    [LibraryImport("libc", EntryPoint = "getxattr", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial nint LinuxGetXattr(string path, byte* name, byte* value, nuint size);

    [LibraryImport("libc", EntryPoint = "setxattr", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int LinuxSetXattr(string path, byte* name, byte* value, nuint size, int flags);
}
