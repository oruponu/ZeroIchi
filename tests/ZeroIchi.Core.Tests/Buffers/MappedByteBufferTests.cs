using ZeroIchi.Models.Buffers;

namespace ZeroIchi.Tests.Buffers;

public sealed class MappedByteBufferTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public MappedByteBufferTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private string CreateTestFile(byte[] content)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, content);
        return path;
    }

    private static FileStream OpenForWrite(string path) =>
        new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

    [Fact]
    public void ReadByte_AfterReleaseMapping_ThrowsObjectDisposed()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));
        buffer.ReleaseMapping();

        Assert.Throws<ObjectDisposedException>(() => buffer.ReadByte(0));
    }

    [Fact]
    public void ReadBytes_CopiesRangeToBufferOffset()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3, 4, 5]));

        var dest = new byte[5];
        buffer.ReadBytes(1, dest, 2, 3);

        Assert.Equal([0, 0, 2, 3, 4], dest);
    }

    [Fact]
    public void ReadBytes_PastEnd_CopiesOnlyAvailable()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));

        var dest = new byte[4];
        buffer.ReadBytes(1, dest, 0, 4);

        Assert.Equal([2, 3, 0, 0], dest);
    }

    [Fact]
    public void ReadBytes_LargeFile_CopiesAcrossPages()
    {
        var content = new byte[3 * 65536 + 123];
        new Random(42).NextBytes(content);
        using var buffer = new MappedByteBuffer(CreateTestFile(content));

        var dest = new byte[content.Length - 1000];
        buffer.ReadBytes(1000, dest, 0, dest.Length);

        Assert.Equal(content.AsSpan(1000).ToArray(), dest);
    }

    [Fact]
    public void ReadBytes_AfterReleaseMapping_ThrowsObjectDisposed()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));
        buffer.ReleaseMapping();

        var dest = new byte[3];
        Assert.Throws<ObjectDisposedException>(() => buffer.ReadBytes(0, dest, 0, 3));
    }

    [Fact]
    public void RestoreMapping_AfterRelease_ReadsAgain()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));
        buffer.ReleaseMapping();

        buffer.RestoreMapping();

        Assert.Equal(2, buffer.ReadByte(1));
    }

    [Fact]
    public void RestoreMapping_WhileMapped_KeepsReading()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));

        buffer.RestoreMapping();

        Assert.Equal(1, buffer.ReadByte(0));
    }

    [Fact]
    public void EmptyFile_ReleaseAndRestore_ReadsNothing()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([]));
        buffer.ReleaseMapping();
        buffer.RestoreMapping();

        var dest = new byte[4];
        buffer.ReadBytes(0, dest, 0, 4);
        Assert.Equal(0, buffer.Length);
    }

    [Fact]
    public void RestoreMapping_FileShrunk_StaysUnmapped()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var buffer = new MappedByteBuffer(path);
        buffer.ReleaseMapping();
        File.WriteAllBytes(path, [1]);

        buffer.RestoreMapping();

        Assert.Throws<ObjectDisposedException>(() => buffer.ReadByte(0));
    }

    [Fact]
    public void RestoreMapping_FileDeleted_StaysUnmapped()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var buffer = new MappedByteBuffer(path);
        buffer.ReleaseMapping();
        File.Delete(path);

        buffer.RestoreMapping();

        Assert.Throws<ObjectDisposedException>(() => buffer.ReadByte(0));
    }

    [Fact]
    public void IsMapped_TracksReleaseAndRestore()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));
        Assert.True(buffer.IsMapped);

        buffer.ReleaseMapping();
        Assert.False(buffer.IsMapped);

        buffer.RestoreMapping();
        Assert.True(buffer.IsMapped);
    }

    [Fact]
    public void UnlockForWrite_KeepsReadingTheSameBytes()
    {
        byte[] content = [1, 2, 3, 4, 5];
        using var buffer = new MappedByteBuffer(CreateTestFile(content));

        buffer.UnlockForWrite();

        Assert.True(buffer.IsReadable);
        Assert.Equal(3, buffer.ReadByte(2));
        Assert.Equal(content, buffer.SliceToArray(0, content.Length));
    }

    [Fact]
    public void UnlockForWrite_LetsThisProcessOverwriteAndExtendTheFile()
    {
        var path = CreateTestFile([1, 2, 3, 4]);
        using var buffer = new MappedByteBuffer(path);

        buffer.UnlockForWrite();
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, MappedByteBuffer.WriterShare))
        {
            fs.Position = 1;
            fs.WriteByte(0xAA);
            fs.SetLength(6);
            fs.SetLength(4);
        }

        Assert.Equal(1, buffer.ReadByte(0));
        Assert.Equal([3, 4], buffer.SliceToArray(2, 2));
        Assert.Equal([1, 0xAA, 3, 4], File.ReadAllBytes(path));
    }

    [Fact]
    public void UnlockForWrite_LetsThisProcessReplaceTheFileAndKeepsReadingTheOldBytes()
    {
        var path = CreateTestFile([1, 2, 3, 4]);
        using var buffer = new MappedByteBuffer(path);

        buffer.UnlockForWrite();
        File.WriteAllBytes(path + ".new", [9]);
        File.Replace(path + ".new", path, destinationBackupFileName: null);

        Assert.Equal([1, 2, 3, 4], buffer.SliceToArray(0, 4));
        Assert.Equal([9], File.ReadAllBytes(path));
    }

    [Fact]
    public void UnlockForWrite_AfterReleaseMapping_StaysUnreadable()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));
        buffer.ReleaseMapping();

        buffer.UnlockForWrite();

        Assert.False(buffer.IsReadable);
        Assert.Throws<ObjectDisposedException>(() => buffer.ReadByte(0));
    }

    [Fact]
    public void RestoreMapping_AfterUnlockForWrite_ReadsThroughTheMapping()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));
        buffer.UnlockForWrite();

        buffer.RestoreMapping();

        Assert.True(buffer.IsMapped);
        Assert.Equal([1, 2, 3], buffer.SliceToArray(0, 3));
    }

    [Fact]
    public void RestoreMapping_AfterUnlockForWrite_WhenTheFileShrank_StopsReading()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var buffer = new MappedByteBuffer(path);
        buffer.UnlockForWrite();
        using (var fs = OpenForWrite(path))
            fs.SetLength(1);

        buffer.RestoreMapping();

        Assert.False(buffer.IsReadable);
        Assert.Throws<ObjectDisposedException>(() => buffer.ReadByte(0));
    }

    [Fact]
    public async Task Reads_WhileUnlockingAndRestoringOnAnotherThread_ReturnTheSameBytes()
    {
        var content = new byte[65536];
        new Random(7).NextBytes(content);
        using var buffer = new MappedByteBuffer(CreateTestFile(content));
        var stop = false;

        var reader = Task.Run(() =>
        {
            var dest = new byte[content.Length];
            for (var i = 0; !Volatile.Read(ref stop); i = (i + 4099) % content.Length)
            {
                Assert.Equal(content[i], buffer.ReadByte(i));
                buffer.ReadBytes(0, dest, 0, dest.Length);
                Assert.Equal(content, dest);
            }
        });
        for (var i = 0; i < 200 && !reader.IsCompleted; i++)
        {
            buffer.UnlockForWrite();
            buffer.RestoreMapping();
        }
        Volatile.Write(ref stop, true);

        await reader;
        Assert.True(buffer.IsMapped);
    }

    [Fact]
    public void IsReadable_FalseAfterReleaseMapping()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([1, 2, 3]));
        Assert.True(buffer.IsReadable);

        buffer.ReleaseMapping();

        Assert.False(buffer.IsReadable);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3 })]
    public void NewBuffer_RejectsWriteAccessFromOthers(byte[] content)
    {
        // Windows-only: file sharing modes are not enforced on Unix.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var path = CreateTestFile(content);
        using var buffer = new MappedByteBuffer(path);

        Assert.Throws<IOException>(() => OpenForWrite(path).Dispose());
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3 })]
    public void RestoreMapping_RejectsWriteAccessFromOthersAgain(byte[] content)
    {
        // Windows-only: file sharing modes are not enforced on Unix.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var path = CreateTestFile(content);
        using var buffer = new MappedByteBuffer(path);
        buffer.ReleaseMapping();
        OpenForWrite(path).Dispose();

        buffer.RestoreMapping();

        Assert.Throws<IOException>(() => OpenForWrite(path).Dispose());
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 2, 3 })]
    public void RestoreMapping_AfterUnlockForWrite_RejectsWriteAccessFromOthersAgain(byte[] content)
    {
        // Windows-only: file sharing modes are not enforced on Unix.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var path = CreateTestFile(content);
        using var buffer = new MappedByteBuffer(path);
        buffer.UnlockForWrite();
        OpenForWrite(path).Dispose();

        buffer.RestoreMapping();

        Assert.Throws<IOException>(() => OpenForWrite(path).Dispose());
    }

    [Fact]
    public void IsMapped_EmptyFile_AlwaysTrue()
    {
        using var buffer = new MappedByteBuffer(CreateTestFile([]));

        buffer.ReleaseMapping();

        Assert.True(buffer.IsMapped);
    }
}
