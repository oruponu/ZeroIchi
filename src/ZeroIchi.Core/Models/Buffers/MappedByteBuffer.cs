using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace ZeroIchi.Models.Buffers;

public sealed class MappedByteBuffer : ByteBuffer
{
    private FileStream? _file;
    private MemoryMappedFile? _mmf;
    private MemoryMappedViewAccessor? _accessor;
    private SafeFileHandle? _sharedHandle;
    private readonly string _filePath;
    private readonly long _length;

    public MappedByteBuffer(string filePath)
    {
        _filePath = filePath;
        _file = OpenFile(filePath);

        try
        {
            _length = _file.Length;
            CreateMapping();
        }
        catch
        {
            ReleaseMapping();
            throw;
        }
    }

    // The handle that keeps an unlocked buffer readable on Windows asks writers to share reads.
    // On Unix the buffer keeps no lock while unlocked, and an exclusive lock still keeps other instances out.
    internal static FileShare WriterShare => OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;

    public override long Length => _length;

    public bool IsMapped => _length == 0 || Volatile.Read(ref _accessor) is not null;

    public bool IsReadable => IsMapped || Volatile.Read(ref _sharedHandle) is not null;

    public override byte ReadByte(long index)
    {
        Span<byte> value = stackalloc byte[1];
        while (true)
        {
            if (Volatile.Read(ref _accessor) is { } accessor)
            {
                try
                {
                    return accessor.ReadByte(index);
                }
                catch (ObjectDisposedException) when (Volatile.Read(ref _accessor) != accessor)
                {
                    continue;
                }
            }

            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _length);
            if (TryReadShared(index, value))
                return value[0];
        }
    }

    public override void ReadBytes(long offset, byte[] buffer, int bufferOffset, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        while (true)
        {
            var accessor = Volatile.Read(ref _accessor);
            if (accessor is null && Volatile.Read(ref _sharedHandle) is null)
            {
                ThrowIfUnreadable();
                return;
            }

            var available = (int)Math.Min(count, _length - offset);
            if (available <= 0) return;

            if (accessor is not null
                    ? TryReadMapped(accessor, offset, buffer, bufferOffset, available)
                    : TryReadShared(offset, buffer.AsSpan(bufferOffset, available)))
                return;
        }
    }

    // ReadArray copies element by element, so copy through the view pointer to get a vectorized memmove
    private static bool TryReadMapped(MemoryMappedViewAccessor accessor, long offset, byte[] buffer, int bufferOffset, int count)
    {
        var handle = accessor.SafeMemoryMappedViewHandle;
        var added = false;
        try
        {
            handle.DangerousAddRef(ref added);
            Marshal.Copy(handle.DangerousGetHandle() + (nint)(accessor.PointerOffset + offset), buffer, bufferOffset, count);
            return true;
        }
        catch (ObjectDisposedException) when (!added)
        {
            return false;
        }
        finally
        {
            if (added) handle.DangerousRelease();
        }
    }

    private bool TryReadShared(long offset, Span<byte> destination)
    {
        var handle = Volatile.Read(ref _sharedHandle);
        if (handle is null)
        {
            ThrowIfUnreadable();
            return false;
        }

        var added = false;
        try
        {
            handle.DangerousAddRef(ref added);
            while (!destination.IsEmpty)
            {
                var read = RandomAccess.Read(handle, destination, offset);
                if (read == 0) throw new EndOfStreamException("The file ended before the requested range.");
                destination = destination[read..];
                offset += read;
            }
            return true;
        }
        catch (ObjectDisposedException) when (!added)
        {
            return false;
        }
        finally
        {
            if (added) handle.DangerousRelease();
        }
    }

    // Reads still return the bytes the buffer had while it is unlocked.
    // Windows keeps a file mapped through a handle locked, so reads switch to a handle that shares writes and deletion.
    // On Unix the mapping object keeps the file handle and its lock open, so only the view is kept.
    public void UnlockForWrite()
    {
        if (_file is null) return;

        if (OperatingSystem.IsWindows())
        {
            Volatile.Write(ref _sharedHandle, File.OpenHandle(
                _filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            ReleaseMappingOnly();
        }
        else
        {
            _mmf?.Dispose();
            _mmf = null;
        }

        _file.Dispose();
        _file = null;
    }

    public void ReleaseMapping()
    {
        ReleaseMappingOnly();
        _file?.Dispose();
        _file = null;
        Interlocked.Exchange(ref _sharedHandle, null)?.Dispose();
    }

    // Called from catch blocks on failure paths, so if the mapping cannot be restored, return without throwing and leave it released
    public void RestoreMapping()
    {
        if (_file is not null) return;

        try
        {
            _file = OpenFile(_filePath);
            if (_file.Length >= _length)
            {
                if (_accessor is null)
                    CreateMapping();
                Interlocked.Exchange(ref _sharedHandle, null)?.Dispose();
                return;
            }
        }
        catch
        {
        }

        ReleaseMapping();
    }

    public override void Dispose()
    {
        ReleaseMapping();
        GC.SuppressFinalize(this);
    }

    private static FileStream OpenFile(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);

    private void CreateMapping()
    {
        // Empty files cannot be memory-mapped, so only the file handle is kept to lock the file
        if (_length == 0) return;

        var mmf = MemoryMappedFile.CreateFromFile(
            _file!, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true);
        try
        {
            _mmf = mmf;
            Volatile.Write(ref _accessor, mmf.CreateViewAccessor(0, _length, MemoryMappedFileAccess.Read));
        }
        catch
        {
            _mmf = null;
            mmf.Dispose();
            throw;
        }
    }

    private void ReleaseMappingOnly()
    {
        Interlocked.Exchange(ref _accessor, null)?.Dispose();
        _mmf?.Dispose();
        _mmf = null;
    }

    private void ThrowIfUnreadable()
    {
        if (!IsReadable)
            throw new ObjectDisposedException(nameof(MappedByteBuffer));
    }
}
