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
}
