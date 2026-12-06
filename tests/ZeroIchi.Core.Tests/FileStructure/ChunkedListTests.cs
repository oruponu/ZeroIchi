using ZeroIchi.Models.FileStructure;

namespace ZeroIchi.Tests.FileStructure;

public sealed class ChunkedListTests
{
    [Fact]
    public void Allocate_ReturnsRangesWhoseElementsKeepTheirValues()
    {
        var list = new ChunkedList<int>(firstChunkLength: 2, maxChunkLength: 8);
        var indices = new int[100];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = list.Allocate(1);
            list[indices[i]] = i;
        }

        for (var i = 0; i < indices.Length; i++) Assert.Equal(i, list[indices[i]]);
    }

    [Fact]
    public void Allocate_StartsWithTheFirstChunkLengthAndDoublesUpToTheLimit()
    {
        var list = new ChunkedList<int>(firstChunkLength: 2, maxChunkLength: 8);
        var lengths = new int[30];
        for (var i = 0; i < lengths.Length; i++) lengths[i] = list.ChunkLengthAt(list.Allocate(1));

        int[] expected = [2, 2, 4, 4, 4, 4, .. Enumerable.Repeat(8, 24)];
        Assert.Equal(expected, lengths);
    }

    [Fact]
    public void Allocate_SkipsTheRestOfAChunkWhenTheRangeDoesNotFit()
    {
        var list = new ChunkedList<int>(firstChunkLength: 2, maxChunkLength: 8);
        var starts = new int[4];
        for (var r = 0; r < starts.Length; r++)
        {
            starts[r] = list.Allocate(3);
            for (var j = 0; j < 3; j++) list[starts[r] + j] = r * 10 + j;
        }

        for (var r = 0; r < starts.Length; r++)
        {
            for (var j = 0; j < 3; j++) Assert.Equal(r * 10 + j, list[starts[r] + j]);
            Assert.Equal([r * 10, r * 10 + 1, r * 10 + 2], list.AsSpan(starts[r], 3).ToArray());
        }
    }

    [Fact]
    public void Allocate_LargerThanAChunkIsContiguous()
    {
        var list = new ChunkedList<int>(firstChunkLength: 2, maxChunkLength: 8);
        var before = list.Allocate(1);
        list[before] = -1;
        var start = list.Allocate(20);
        for (var i = 0; i < 20; i++) list[start + i] = i;
        var after = list.Allocate(1);
        list[after] = -2;

        Assert.Equal(Enumerable.Range(0, 20), list.AsSpan(start, 20).ToArray());
        Assert.Equal(-1, list[before]);
        Assert.Equal(-2, list[after]);
    }

    [Fact]
    public void AsSpan_EmptyRangeAtTheEndOfAFullChunkIsEmpty()
    {
        var list = new ChunkedList<int>(firstChunkLength: 8, maxChunkLength: 8);
        var start = 0;
        for (var i = 0; i < 4; i++) start = list.Allocate(8);

        Assert.True(list.AsSpan(start + 8, 0).IsEmpty);
    }

    [Fact]
    public void Elements_DoNotMoveWhenTheListGrows()
    {
        var list = new ChunkedList<int>(firstChunkLength: 2, maxChunkLength: 8);
        var firstIndex = list.Allocate(1);
        ref var first = ref list[firstIndex];
        for (var i = 0; i < 1000; i++) list.Allocate(1);

        first = 42;

        Assert.Equal(42, list[firstIndex]);
    }

    [Fact]
    public void MaxChunkLength_DefaultsToTheSmallestLargeObjectArray()
    {
        Assert.Equal(16384, new ChunkedList<long>(16).MaxChunkLength);
    }

    [Fact]
    public void Allocate_RejectsAnEmptyRange()
    {
        var list = new ChunkedList<int>(firstChunkLength: 2, maxChunkLength: 8);

        Assert.Throws<ArgumentOutOfRangeException>(() => list.Allocate(0));
    }

    [Fact]
    public void Allocate_ThrowsWhenTheIndexWouldOverflow()
    {
        var list = new ChunkedList<byte>(firstChunkLength: 1, maxChunkLength: 1 << 30);
        var first = list.Allocate(1);
        list[first] = 7;
        Assert.Equal(1 << 30, list.Allocate(1));
        Assert.Equal((1 << 30) + 1, list.Allocate(1));

        Assert.Throws<InvalidOperationException>(() => list.Allocate(1));
        Assert.Equal(7, list[first]);
    }
}
