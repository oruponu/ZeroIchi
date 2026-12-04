using ZeroIchi.Models;
using ZeroIchi.Models.Buffers;

namespace ZeroIchi.Tests;

public sealed class BinaryDocumentSnapshotReaderTests : IDisposable
{
    private const int FileLength = 262144;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ZeroIchiTests_" + Guid.NewGuid().ToString("N"));

    public BinaryDocumentSnapshotReaderTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private string CreateTestFile(byte[] content)
    {
        var path = Path.Combine(_tempDir, Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllBytes(path, content);
        return path;
    }

    private static byte[] ReadAll(ByteBuffer buffer) => buffer.SliceToArray(0, (int)buffer.Length);

    [Fact]
    public async Task SaveAsync_WhileASnapshotIsAlive_ThrowsWithoutTouchingTheFile()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [9]);
        using var snapshot = doc.CreateSnapshot();

        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SaveAsync());

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path));
        Assert.Equal([9, 1, 2, 3], ReadAll(snapshot));
    }

    [Fact]
    public async Task SaveAsync_InPlaceWhileASnapshotIsAlive_Throws()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(0, 9);
        using var snapshot = doc.CreateSnapshot();

        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SaveAsync());

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public void Save_WhileASnapshotIsAlive_Throws()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [9]);
        using var snapshot = doc.CreateSnapshot();

        Assert.Throws<InvalidOperationException>(doc.Save);
    }

    [Fact]
    public async Task SaveAsAsync_WhileASnapshotIsAlive_ThrowsWithoutCreatingTheFile()
    {
        using var doc = BinaryDocument.CreateNew();
        doc.AppendByte(1);
        using var snapshot = doc.CreateSnapshot();
        var target = Path.Combine(_tempDir, "target.bin");

        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SaveAsAsync(target));

        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task SaveAsync_AfterTheSnapshotIsDisposed_Saves()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [9]);
        doc.CreateSnapshot().Dispose();

        await doc.SaveAsync();

        Assert.Equal([9, 1, 2, 3], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task SaveAsync_SnapshotDisposedTwice_StillCountsTheOtherSnapshot()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [9]);
        var first = doc.CreateSnapshot();
        var second = doc.CreateSnapshot();

        first.Dispose();
        first.Dispose();
        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SaveAsync());

        second.Dispose();
        await doc.SaveAsync();
        Assert.Equal([9, 1, 2, 3], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task CreateSnapshot_WhileSaving_Throws()
    {
        var path = CreateTestFile(new byte[FileLength]);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        GatedByteBuffer? gate = null;
        doc.SaveSourceWrapper = s => gate = new GatedByteBuffer(s);

        var save = doc.SaveAsync();
        try
        {
            Assert.Throws<InvalidOperationException>(() => doc.CreateSnapshot());
        }
        finally
        {
            gate!.OpenAll();
            await save;
        }
    }

    [Fact]
    public void Dispose_WhileASnapshotIsAlive_KeepsTheOriginalUntilTheSnapshotIsDisposed()
    {
        var path = CreateTestFile([1, 2, 3]);
        var doc = BinaryDocument.Open(path);
        var original = (MappedByteBuffer)doc.Original;
        var snapshot = doc.CreateSnapshot();

        doc.Dispose();

        Assert.True(original.IsMapped);
        Assert.Equal([1, 2, 3], ReadAll(snapshot));

        snapshot.Dispose();

        Assert.False(original.IsMapped);
    }

    [Fact]
    public void Dispose_WithoutSnapshots_ReleasesTheOriginalImmediately()
    {
        var path = CreateTestFile([1, 2, 3]);
        var doc = BinaryDocument.Open(path);
        var original = (MappedByteBuffer)doc.Original;
        doc.CreateSnapshot().Dispose();

        doc.Dispose();

        Assert.False(original.IsMapped);
    }

    [Fact]
    public void LiveSnapshotCount_TracksCreatedAndDisposedSnapshots()
    {
        using var doc = BinaryDocument.CreateNew();

        var first = doc.CreateSnapshot();
        var second = doc.CreateSnapshot();
        Assert.Equal(2, doc.LiveSnapshotCount);

        first.Dispose();
        first.Dispose();
        Assert.Equal(1, doc.LiveSnapshotCount);

        second.Dispose();
        Assert.Equal(0, doc.LiveSnapshotCount);
    }

    [Fact]
    public void CreateSequentialSnapshot_ReadsTheCurrentContent()
    {
        var path = CreateTestFile([1, 2, 3, 4]);
        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(1, 9);
        doc.InsertBytes(4, [5, 6]);

        using var snapshot = doc.CreateSequentialSnapshot();

        Assert.Equal([1, 9, 3, 4, 5, 6], ReadAll(snapshot));
    }

    [Fact]
    public void CreateSequentialSnapshot_ReadsTheOriginalWithoutTheMapping()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var doc = BinaryDocument.Open(path);
        using var snapshot = doc.CreateSequentialSnapshot();

        ((MappedByteBuffer)doc.Original).ReleaseMapping();

        Assert.Equal([1, 2, 3], ReadAll(snapshot));
    }

    [Fact]
    public void CreateSequentialSnapshot_ForANewDocument_ReadsTheContent()
    {
        using var doc = BinaryDocument.CreateNew();
        doc.AppendByte(7);

        using var snapshot = doc.CreateSequentialSnapshot();

        Assert.Equal([7], ReadAll(snapshot));
    }

    [Fact]
    public async Task SaveAsync_WhileASequentialSnapshotIsAlive_Throws()
    {
        var path = CreateTestFile([1, 2, 3]);
        using var doc = BinaryDocument.Open(path);
        doc.WriteByte(0, 9);
        var snapshot = doc.CreateSequentialSnapshot();

        Assert.Equal(1, doc.LiveSnapshotCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() => doc.SaveAsync());

        snapshot.Dispose();
        Assert.Equal(0, doc.LiveSnapshotCount);
        await doc.SaveAsync();
        Assert.Equal([9, 2, 3], await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task CreateSequentialSnapshot_WhileSaving_Throws()
    {
        var path = CreateTestFile(new byte[FileLength]);
        using var doc = BinaryDocument.Open(path);
        doc.InsertBytes(0, [0xAA]);
        GatedByteBuffer? gate = null;
        doc.SaveSourceWrapper = s => gate = new GatedByteBuffer(s);

        var save = doc.SaveAsync();
        try
        {
            Assert.Throws<InvalidOperationException>(() => doc.CreateSequentialSnapshot());
        }
        finally
        {
            gate!.OpenAll();
            await save;
        }
    }

    [Fact]
    public void CreateSequentialSnapshot_FileResizedExternally_Throws()
    {
        // Unix-only: Windows does not let another program resize a file the document has open.
        if (OperatingSystem.IsWindows()) return;

        var path = CreateTestFile([1, 2, 3, 4]);
        using var doc = BinaryDocument.Open(path);
        TestFiles.ResizeFromAnotherHandle(path, 2);

        Assert.Throws<IOException>(() => doc.CreateSequentialSnapshot());
        Assert.Equal(0, doc.LiveSnapshotCount);
    }
}
