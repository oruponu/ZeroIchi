using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ZeroIchi.Models.IO;

internal static unsafe partial class FileIdentity
{
    private const uint FileReadAttributes = 0x80;
    private const uint FileShareAll = 7;
    private const uint OpenExisting = 3;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const int FileIdInfoClass = 18;
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const int Enoent = 2;
    private const int StatBufferSize = 256;

    public static FileId Get(string path) => OperatingSystem.IsWindows() ? GetWindows(path) : GetUnix(path);

    // Some network redirectors report zero instead of a real file index
    internal static FileId Create(string path, ulong device, UInt128 index) =>
        index == UInt128.Zero
            ? throw new IOException($"Could not get the file identity of '{path}': the file system reported no file ID.")
            : new FileId(device, index);

    private static FileId GetWindows(string path)
    {
        using var handle = CreateFile(
            ToExtendedLengthPath(path), FileReadAttributes, FileShareAll, 0, OpenExisting, FileFlagBackupSemantics, 0);
        if (handle.IsInvalid)
            throw CreateWindowsException(path, Marshal.GetLastPInvokeError());

        // The 64-bit index of GetFileInformationByHandle is not unique on ReFS, so prefer the 128-bit file ID
        if (GetFileInformationByHandleEx(handle, FileIdInfoClass, out var idInfo, (uint)sizeof(FileIdInformation)))
            return Create(path, idInfo.VolumeSerialNumber, new UInt128(idInfo.FileIdHigh, idInfo.FileIdLow));

        if (!GetFileInformationByHandle(handle, out var info))
            throw CreateWindowsException(path, Marshal.GetLastPInvokeError());

        return Create(path, info.VolumeSerialNumber, (ulong)info.FileIndexHigh << 32 | info.FileIndexLow);
    }

    private static string ToExtendedLengthPath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        if (fullPath.StartsWith(@"\\?\", StringComparison.Ordinal) || fullPath.StartsWith(@"\\.\", StringComparison.Ordinal))
            return fullPath;

        return fullPath.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + fullPath[2..]
            : @"\\?\" + fullPath;
    }

    private static IOException CreateWindowsException(string path, int error) =>
        error is ErrorFileNotFound or ErrorPathNotFound
            ? new FileNotFoundException($"Could not find file '{path}'.", path)
            : new IOException($"Could not get the file identity of '{path}': {Marshal.GetPInvokeErrorMessage(error)}");

    // Older glibc has no exported stat symbol, and libc may not be resolvable at all
    internal static int CallNative(string path, Func<int> call)
    {
        try
        {
            return call();
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            throw new IOException($"Could not get the file identity of '{path}': the native stat function is unavailable.", e);
        }
    }

    private static FileId GetUnix(string path)
    {
        var buffer = stackalloc byte[StatBufferSize];
        var address = (nint)buffer;
        var result = CallNative(path, () => OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? StatInode64(path, (byte*)address)
            : Stat(path, (byte*)address));
        if (result != 0)
        {
            var error = Marshal.GetLastPInvokeError();
            throw error == Enoent
                ? new FileNotFoundException($"Could not find file '{path}'.", path)
                : new IOException($"Could not get the file identity of '{path}': {Marshal.GetPInvokeErrorMessage(error)}");
        }

        var stat = new ReadOnlySpan<byte>(buffer, StatBufferSize);
        var device = OperatingSystem.IsMacOS()
            ? (uint)BinaryPrimitives.ReadInt32LittleEndian(stat)
            : BinaryPrimitives.ReadUInt64LittleEndian(stat);
        return Create(path, device, BinaryPrimitives.ReadUInt64LittleEndian(stat[8..]));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ByHandleFileInformation
    {
        public uint FileAttributes;
        public uint CreationTimeLow;
        public uint CreationTimeHigh;
        public uint LastAccessTimeLow;
        public uint LastAccessTimeHigh;
        public uint LastWriteTimeLow;
        public uint LastWriteTimeHigh;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdInformation
    {
        public ulong VolumeSerialNumber;
        public ulong FileIdLow;
        public ulong FileIdHigh;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(
        string fileName, uint desiredAccess, uint shareMode, nint securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, nint templateFile);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandle(SafeFileHandle file, out ByHandleFileInformation information);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(
        SafeFileHandle file, int informationClass, out FileIdInformation information, uint bufferSize);

    [LibraryImport("libc", EntryPoint = "stat", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int Stat(string path, byte* buffer);

    [LibraryImport("libc", EntryPoint = "stat$INODE64", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial int StatInode64(string path, byte* buffer);
}
