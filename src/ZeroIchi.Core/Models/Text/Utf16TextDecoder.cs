using System;
using System.Buffers.Binary;

namespace ZeroIchi.Models.Text;

public static class Utf16TextDecoder
{
    // Decodes data from data[0], which must start a code unit, and writes the cells for data[start .. start + cells.Length]
    public static void Decode(ReadOnlySpan<byte> data, bool bigEndian, int start, Span<TextCell> cells)
    {
        var end = start + cells.Length;
        var i = 0;
        while (i < end)
        {
            if (i + 1 >= data.Length)
            {
                TextCellWriter.WriteDots(cells, i - start, 1);
                return;
            }

            var unit = ReadUnit(data[i..], bigEndian);
            if (char.IsHighSurrogate(unit) && i + 3 < data.Length
                && ReadUnit(data[(i + 2)..], bigEndian) is var low && char.IsLowSurrogate(low))
            {
                TextCellWriter.WriteCharacter(cells, i - start, char.ConvertToUtf32(unit, low), 4);
                i += 4;
                continue;
            }

            if (char.IsSurrogate(unit))
                TextCellWriter.WriteDots(cells, i - start, 2);
            else
                TextCellWriter.WriteCharacter(cells, i - start, unit, 2);
            i += 2;
        }
    }

    private static char ReadUnit(ReadOnlySpan<byte> data, bool bigEndian) => (char)(bigEndian
        ? BinaryPrimitives.ReadUInt16BigEndian(data)
        : BinaryPrimitives.ReadUInt16LittleEndian(data));
}
