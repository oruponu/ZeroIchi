using System.Collections;
using System.Collections.Specialized;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Text;
using ZeroIchi.ViewModels;

namespace ZeroIchi.Tests.ViewModels;

public sealed class SearchResultListTests
{
    private readonly CountingByteBuffer _buffer = new();

    private SearchResultList Create(params long[] offsets) => new(_buffer, offsets, 1, TextColumnEncoding.Ascii);

    private static IEnumerable<long> Offsets(IEnumerable rows) => rows.Cast<SearchResult>().Select(row => row.Offset);

    private static List<NotifyCollectionChangedEventArgs> Record(SearchResultList list)
    {
        var changes = new List<NotifyCollectionChangedEventArgs>();
        list.CollectionChanged += (_, e) => changes.Add(e);
        return changes;
    }

    [Fact]
    public void Rows_AreReadOnlyWhenAccessed()
    {
        var list = Create([.. Enumerable.Range(0, 100_000).Select(i => i * 2L)]);

        Assert.Equal(100_000, list.Count);
        Assert.Equal(0, _buffer.ReadCount);

        Assert.Equal(199_998, list[99_999].Offset);
        Assert.NotEqual(0, _buffer.ReadCount);
    }

    [Fact]
    public void Extend_ReportsTheInsertedRanges()
    {
        var list = Create(100, 200);
        var changes = Record(list);
        var counts = new List<int>();
        list.CollectionChanged += (_, _) => counts.Add(list.Count);

        list.Extend([10, 20, 100, 200, 300], start: 100);

        Assert.All(changes, e => Assert.Equal(NotifyCollectionChangedAction.Add, e.Action));
        Assert.Equal([(0, 2), (4, 1)], changes.Select(e => (e.NewStartingIndex, e.NewItems!.Count)));
        Assert.Equal([4, 5], counts);
        Assert.Equal(0, _buffer.ReadCount);
        Assert.Equal([10, 20, 100, 200, 300], Offsets(list));
        Assert.Equal([10, 20], Offsets(changes[0].NewItems!));
        Assert.Equal([300], Offsets(changes[1].NewItems!));
    }

    [Fact]
    public void Extend_InsertsBetweenTheTwoParts()
    {
        var list = Create(10, 100, 200);
        var changes = Record(list);

        list.Extend([10, 20, 100, 200], start: 100);

        var change = Assert.Single(changes);
        Assert.Equal((1, 1), (change.NewStartingIndex, change.NewItems!.Count));
        Assert.Equal([10, 20, 100, 200], Offsets(list));
    }

    [Fact]
    public void Extend_WithoutNewMatches_ReportsNothing()
    {
        var list = Create(10, 100);
        var changes = Record(list);

        list.Extend([10, 100], start: 100);

        Assert.Empty(changes);
    }

    [Fact]
    public void IndexOf_FindsARowByItsOffset()
    {
        var list = Create(10, 20);

        Assert.Equal(1, ((IList)list).IndexOf(list[1]));
        Assert.Equal(-1, ((IList)list).IndexOf(list[1] with { Offset = 15 }));
        Assert.Equal(-1, ((IList)list).IndexOf("20"));
    }

    [Fact]
    public void Result_IsNamedByItsAddress() => Assert.Equal("0001F000", Create(0x1F000)[0].ToString());

    [Fact]
    public void Addresses_HaveTheSameLengthAcrossFourGigabytes()
    {
        var list = new SearchResultList(new CountingByteBuffer(0x200000000), [0xFFFFFFF0, 0x100000000], 1, TextColumnEncoding.Ascii);

        Assert.Equal(["00FFFFFFF0", "0100000000"], list.Select(row => row.Address));
    }

    private sealed class CountingByteBuffer(long length = 0x40000) : ByteBuffer
    {
        public int ReadCount { get; private set; }

        public override long Length => length;

        public override byte ReadByte(long index)
        {
            ReadCount++;
            return 0;
        }

        public override void ReadBytes(long offset, byte[] buffer, int bufferOffset, int count)
        {
            ReadCount++;
            buffer.AsSpan(bufferOffset, count).Clear();
        }
    }
}
