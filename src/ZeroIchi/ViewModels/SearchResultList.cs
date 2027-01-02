using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using ZeroIchi.Models;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Search;
using ZeroIchi.Models.Text;

namespace ZeroIchi.ViewModels;

public sealed record SearchResult(long Offset, int AddressLength, SearchMatchPreview Preview)
{
    public string Address => Offset.ToString($"X{AddressLength}", CultureInfo.InvariantCulture);

    public override string ToString() => Address;
}

// Avalonia requires IList for collections that report changes
public sealed class SearchResultList(ByteBuffer buffer, long[] offsets, int matchLength, TextColumnEncoding encoding)
    : IReadOnlyList<SearchResult>, IList, INotifyCollectionChanged
{
    private long[] _offsets = offsets;

    public static SearchResultList Empty { get; } = new(new ArrayByteBuffer([]), [], 0, TextColumnEncoding.Ascii);

    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    public int Count { get; private set; } = offsets.Length;

    public SearchResult this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            var offset = _offsets[index];
            return new SearchResult(offset, OffsetText.DigitsFor(buffer.Length),
                SearchMatchPreview.Read(buffer, offset, matchLength, encoding));
        }
    }

    // New offsets must follow the existing ones on each side of start
    public void Extend(long[] offsets, long start)
    {
        var oldSplit = CountBefore(_offsets, start);

        _offsets = offsets;
        Insert(oldSplit, CountBefore(offsets, start) - oldSplit);
        Insert(Count, offsets.Length - Count);

        void Insert(int index, int count)
        {
            if (count == 0) return;

            Count += count;
            var added = new SearchResultList(buffer, offsets[index..(index + count)], matchLength, encoding);
            CollectionChanged?.Invoke(this,
                new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, added, index));
        }
    }

    public IEnumerator<SearchResult> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
            yield return this[i];
    }

    private static int CountBefore(long[] offsets, long start)
    {
        var index = Array.BinarySearch(offsets, start);
        return index >= 0 ? index : ~index;
    }

    private int IndexOf(object? value)
    {
        var index = value is SearchResult result ? Array.BinarySearch(_offsets, 0, Count, result.Offset) : -1;
        return Math.Max(index, -1);
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    object? IList.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    bool IList.IsFixedSize => false;
    bool IList.IsReadOnly => true;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;

    bool IList.Contains(object? value) => IndexOf(value) >= 0;
    int IList.IndexOf(object? value) => IndexOf(value);

    void ICollection.CopyTo(Array array, int index)
    {
        foreach (var result in this)
            array.SetValue(result, index++);
    }

    int IList.Add(object? value) => throw new NotSupportedException();
    void IList.Clear() => throw new NotSupportedException();
    void IList.Insert(int index, object? value) => throw new NotSupportedException();
    void IList.Remove(object? value) => throw new NotSupportedException();
    void IList.RemoveAt(int index) => throw new NotSupportedException();
}
