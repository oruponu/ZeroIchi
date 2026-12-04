using ZeroIchi.Models;

namespace ZeroIchi.Tests;

public sealed class BinaryDocumentSnapshotReaderTests
{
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
