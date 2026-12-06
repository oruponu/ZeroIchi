using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace ZeroIchi.Models.FileStructure;

// Elements never move once allocated
internal sealed class ChunkedList<T>
{
    private const int LargeObjectThreshold = 85_000;

    private readonly int _shift;
    private readonly int _mask;
    private Chunk[] _chunks = new Chunk[4];
    private int _slotCount;
    private int _nextLength;
    private int _currentLength;
    private int _used;

    public ChunkedList(int firstChunkLength, int maxChunkLength = 0)
    {
        if (maxChunkLength == 0) maxChunkLength = DefaultMaxChunkLength();
        if (!BitOperations.IsPow2(maxChunkLength))
            throw new ArgumentOutOfRangeException(nameof(maxChunkLength), "The length must be a power of two.");
        if (!BitOperations.IsPow2(firstChunkLength) || firstChunkLength > maxChunkLength)
            throw new ArgumentOutOfRangeException(nameof(firstChunkLength),
                "The length must be a power of two that does not exceed the maximum chunk length.");
        MaxChunkLength = maxChunkLength;
        _shift = BitOperations.Log2((uint)maxChunkLength);
        _mask = maxChunkLength - 1;
        _nextLength = firstChunkLength;
    }

    public int MaxChunkLength { get; }

    public ref T this[int index]
    {
        get
        {
            ref var chunk = ref _chunks[index >> _shift];
            return ref chunk.Array[chunk.Base + (index & _mask)];
        }
    }

    public int Allocate(int count)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        if (count > MaxChunkLength) return AllocateDedicated(count);
        if (_used + count > _currentLength) AddChunk(count);
        var index = ((_slotCount - 1) << _shift) | _used;
        _used += count;
        return index;
    }

    public Span<T> AsSpan(int start, int length)
    {
        if (length == 0) return [];
        var chunk = _chunks[start >> _shift];
        return chunk.Array.AsSpan(chunk.Base + (start & _mask), length);
    }

    internal int ChunkLengthAt(int index) => _chunks[index >> _shift].Array.Length;

    private void AddChunk(int count)
    {
        var length = Math.Min(Math.Max(_nextLength, (int)BitOperations.RoundUpToPowerOf2((uint)count)), MaxChunkLength);
        EnsureIndexRange(length);
        EnsureSlots(1);
        _chunks[_slotCount++] = new Chunk(new T[length], 0);
        _currentLength = length;
        _used = 0;
        _nextLength = Math.Min(length * 2, MaxChunkLength);
    }

    private int AllocateDedicated(int count)
    {
        var slots = (int)(((long)count + _mask) >> _shift);
        EnsureIndexRange(count);
        EnsureSlots(slots);
        var array = new T[count];
        var start = _slotCount;
        for (var i = 0; i < slots; i++) _chunks[_slotCount++] = new Chunk(array, i << _shift);
        _currentLength = 0;
        _used = 0;
        return start << _shift;
    }

    private void EnsureIndexRange(int length)
    {
        if (((long)_slotCount << _shift) + length - 1 > int.MaxValue)
            throw new InvalidOperationException("The list cannot hold more elements.");
    }

    private void EnsureSlots(int count)
    {
        if (_slotCount + count > _chunks.Length)
            Array.Resize(ref _chunks, Math.Max(_chunks.Length * 2, _slotCount + count));
    }

    private static int DefaultMaxChunkLength()
    {
        var size = Unsafe.SizeOf<T>();
        return (int)BitOperations.RoundUpToPowerOf2((uint)((LargeObjectThreshold + size - 1) / size));
    }

    private readonly record struct Chunk(T[] Array, int Base);
}
