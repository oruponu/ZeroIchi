using System;
using System.Buffers;
using ZeroIchi.Models.Buffers;

namespace ZeroIchi.Models.Text;

public static class TextColumnDecoder
{
    private const int MaxLookback = 64 * 1024;
    private const int LookbackChunkSize = 1024;

    // Also reads the bytes around the range to recognize characters that cross it
    public static void Decode(ByteBuffer buffer, TextColumnEncoding encoding, long offset, Span<TextCell> cells,
        bool shiftUtf16 = false)
    {
        var utf16Start = shiftUtf16 && encoding is TextColumnEncoding.Utf16Le or TextColumnEncoding.Utf16Be ? 1 : 0;
        if (offset < utf16Start && !cells.IsEmpty)
        {
            TextCellWriter.WriteDots(cells, 0, 1);
            cells = cells[1..];
            offset++;
        }
        if (cells.IsEmpty) return;

        var from = encoding switch
        {
            TextColumnEncoding.ShiftJis => FindShiftJisStart(buffer, offset),
            TextColumnEncoding.Utf16Le or TextColumnEncoding.Utf16Be =>
                Math.Max(utf16Start, offset - (offset - utf16Start) % 2 - 2),
            _ => Math.Max(0, offset - Utf8TextDecoder.Lookaround),
        };
        var to = Math.Min(buffer.Length, offset + cells.Length + Utf8TextDecoder.Lookaround);
        var length = (int)(to - from);
        var start = (int)(offset - from);
        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            buffer.ReadBytes(from, rented, 0, length);
            var data = rented.AsSpan(0, length);
            switch (encoding)
            {
                case TextColumnEncoding.Utf8:
                    Utf8TextDecoder.Decode(data, start, cells);
                    break;
                case TextColumnEncoding.ShiftJis:
                    ShiftJisTextDecoder.Decode(data, start, cells);
                    break;
                case TextColumnEncoding.Utf16Le:
                case TextColumnEncoding.Utf16Be:
                    Utf16TextDecoder.Decode(data, encoding == TextColumnEncoding.Utf16Be, start, cells);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(encoding));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    // Returns offset, or the byte before it when that byte is the first of a character
    private static long FindShiftJisStart(ByteBuffer buffer, long offset)
    {
        var limit = Math.Max(0, offset - MaxLookback);
        var chunk = ArrayPool<byte>.Shared.Rent(LookbackChunkSize);
        try
        {
            var position = offset;
            while (position > limit)
            {
                var count = (int)Math.Min(LookbackChunkSize, position - limit);
                position -= count;
                buffer.ReadBytes(position, chunk, 0, count);
                var leadBytes = ShiftJisTextDecoder.CountTrailingLeadBytes(chunk.AsSpan(0, count));
                if (leadBytes < count)
                    return offset - (offset - position - count + leadBytes) % 2;
            }
            return offset - offset % 2;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }
}
