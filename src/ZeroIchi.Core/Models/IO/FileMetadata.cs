using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ZeroIchi.Models.IO;

internal static unsafe partial class FileMetadata
{
    private const int Erange = 34;
    private const int MacEnotsup = 45;
    private const int MacEnoattr = 93;
    private const int MacEopnotsupp = 102;
    private const int ReadAttempts = 4;

    private static int AttributeNotFound => OperatingSystem.IsLinux() ? Enodata : MacEnoattr;

    // Windows File.Replace keeps the attributes itself
    public static void Copy(string sourcePath, string destinationPath)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) return;

        var mode = ModeToCopy(File.GetUnixFileMode(sourcePath), OperatingSystem.IsLinux());
        CopyExtendedAttributes(sourcePath, destinationPath);
        mode = RestrictGroupToAcl(mode, sourcePath, destinationPath);

        // Set the mode last so that a read-only mode does not block writing the attributes
        try
        {
            // Some FAT and CIFS mounts show another user as the owner, where even setting the same mode fails
            if (File.GetUnixFileMode(destinationPath) != mode)
                File.SetUnixFileMode(destinationPath, mode);
        }
        catch (IOException ex) when (IsUnsupportedError(ex.HResult))
        {
        }
    }

    internal static bool IsUnsupportedError(int errno) => IsUnsupportedError(errno, OperatingSystem.IsLinux());

    internal static bool IsUnsupportedError(int errno, bool isLinux) =>
        isLinux ? errno is LinuxEnotsup : errno is MacEnotsup or MacEopnotsupp;

    // Linux drops setuid and setgid when an ordinary user writes to a file, so replacing it does the same
    internal static UnixFileMode ModeToCopy(UnixFileMode mode, bool isLinux) =>
        isLinux ? mode & PermissionBits : mode;

    // On Linux the other namespaces (security, system, trusted) are left to the OS and the folder
    internal static bool ShouldCopyAttribute(ReadOnlySpan<byte> name, bool isLinux) =>
        !isLinux || name.StartsWith("user."u8);

    private static void CopyExtendedAttributes(string sourcePath, string destinationPath)
    {
        var names = ReadNames(sourcePath);
        if (names is null) return;

        fixed (byte* namesPointer = names)
        {
            var start = 0;
            while (start < names.Length)
            {
                var end = Array.IndexOf(names, (byte)0, start);
                if (end < 0) break;
                if (end > start && ShouldCopyAttribute(names.AsSpan(start, end - start), OperatingSystem.IsLinux()))
                {
                    var name = namesPointer + start;
                    var value = ReadValue(sourcePath, name);
                    if (value is not null && !WriteValue(destinationPath, name, value))
                        return;
                }
                start = end + 1;
            }
        }
    }

    // Returns null when the file system does not support extended attributes
    private static byte[]? ReadNames(string path)
    {
        for (var attempt = 0; attempt < ReadAttempts; attempt++)
        {
            var size = ListXattr(path, null, 0);
            if (size < 0)
            {
                var error = Marshal.GetLastPInvokeError();
                if (IsUnsupportedError(error)) return null;
                throw CreateException($"Could not list the extended attributes of '{path}'", error);
            }
            if (size == 0) return [];

            var buffer = new byte[size];
            nint read;
            fixed (byte* pointer = buffer)
                read = ListXattr(path, pointer, (nuint)buffer.Length);
            if (read >= 0) return buffer[..(int)read];

            var readError = Marshal.GetLastPInvokeError();
            if (IsUnsupportedError(readError)) return null;
            if (readError != Erange)
                throw CreateException($"Could not list the extended attributes of '{path}'", readError);
        }

        throw new IOException($"Could not list the extended attributes of '{path}': they kept changing while being read.");
    }

    // Returns null when there is no such attribute, such as one removed after it was listed
    private static byte[]? ReadValue(string path, byte* name, bool nullIfUnsupported = false)
    {
        for (var attempt = 0; attempt < ReadAttempts; attempt++)
        {
            var size = GetXattr(path, name, null, 0);
            if (size < 0)
            {
                var error = Marshal.GetLastPInvokeError();
                if (error == AttributeNotFound || nullIfUnsupported && IsUnsupportedError(error)) return null;
                throw CreateException($"Could not read the extended attribute '{DecodeName(name)}' of '{path}'", error);
            }

            var buffer = new byte[size];
            if (size == 0) return buffer;

            nint read;
            fixed (byte* pointer = buffer)
                read = GetXattr(path, name, pointer, (nuint)buffer.Length);
            if (read >= 0) return buffer[..(int)read];

            var readError = Marshal.GetLastPInvokeError();
            if (readError == AttributeNotFound) return null;
            if (readError != Erange)
                throw CreateException($"Could not read the extended attribute '{DecodeName(name)}' of '{path}'", readError);
        }

        throw new IOException(
            $"Could not read the extended attribute '{DecodeName(name)}' of '{path}': it kept changing while being read.");
    }

    // Returns false when the file system does not support extended attributes
    private static bool WriteValue(string path, byte* name, byte[] value)
    {
        int result;
        byte placeholder = 0;
        fixed (byte* pointer = value)
            result = SetXattr(path, name, value.Length == 0 ? &placeholder : pointer, (nuint)value.Length);
        if (result == 0) return true;

        var error = Marshal.GetLastPInvokeError();
        if (IsUnsupportedError(error)) return false;
        throw CreateException($"Could not write the extended attribute '{DecodeName(name)}' to '{path}'", error);
    }

    private static string DecodeName(byte* name) =>
        Encoding.UTF8.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(name));

    private static IOException CreateException(string message, int error) =>
        new($"{message}: {Marshal.GetPInvokeErrorMessage(error)}");

    private static nint ListXattr(string path, byte* nameBuffer, nuint size) => OperatingSystem.IsLinux()
        ? LinuxListXattr(path, nameBuffer, size)
        : MacListXattr(path, nameBuffer, size, 0);

    private static nint GetXattr(string path, byte* name, byte* value, nuint size) => OperatingSystem.IsLinux()
        ? LinuxGetXattr(path, name, value, size)
        : MacGetXattr(path, name, value, size, 0, 0);

    private static int SetXattr(string path, byte* name, byte* value, nuint size) => OperatingSystem.IsLinux()
        ? LinuxSetXattr(path, name, value, size, 0)
        : MacSetXattr(path, name, value, size, 0, 0);

    [LibraryImport("libc", EntryPoint = "listxattr", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial nint MacListXattr(string path, byte* nameBuffer, nuint size, int options);

    [LibraryImport("libc", EntryPoint = "getxattr", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial nint MacGetXattr(string path, byte* name, byte* value, nuint size, uint position, int options);

    [LibraryImport("libc", EntryPoint = "setxattr", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int MacSetXattr(string path, byte* name, byte* value, nuint size, uint position, int options);
}
