using System;
using System.Globalization;
using System.Text;

namespace ZeroIchi.Models.Text;

public static class Utf8TextDecoder
{
    public const int Lookaround = 3;

    private static readonly TextCell Dot = new(TextCellKind.Dot, 0, 1, 0);

    // Decodes data from data[0] and writes the cells for data[start .. start + cells.Length]
    public static void Decode(ReadOnlySpan<byte> data, int start, Span<TextCell> cells)
    {
        var end = start + cells.Length;
        var i = 0;
        while (i < end)
        {
            var length = ReadCharacter(data[i..], out var codePoint);
            if (length == 0)
            {
                // Bytes of an ill-formed sequence become dots one by one; decoding resumes at the failing byte
                var failed = Math.Max(1, -codePoint);
                for (var k = 0; k < failed; k++)
                    Write(cells, i + k - start, Dot);
                i += failed;
                continue;
            }

            if (length == 1)
            {
                Write(cells, i - start, codePoint is >= 0x20 and <= 0x7E
                    ? new TextCell(TextCellKind.Single, codePoint, 1, 0)
                    : Dot);
            }
            else if (IsHidden(codePoint))
            {
                for (var k = 0; k < length; k++)
                    Write(cells, i + k - start, Dot);
            }
            else
            {
                for (var k = 0; k < length; k++)
                {
                    var kind = k == 0 ? TextCellKind.Lead : TextCellKind.Continuation;
                    Write(cells, i + k - start, new TextCell(kind, codePoint, (byte)length, (byte)k));
                }
            }
            i += length;
        }
    }

    private static void Write(Span<TextCell> cells, int index, TextCell cell)
    {
        if ((uint)index < (uint)cells.Length)
            cells[index] = cell;
    }

    // Returns the byte count of a well-formed character (Unicode Table 3-7), or 0 with codePoint set to
    // minus the number of bytes that form the maximal ill-formed subpart
    private static int ReadCharacter(ReadOnlySpan<byte> data, out int codePoint)
    {
        var lead = data[0];
        if (lead < 0x80)
        {
            codePoint = lead;
            return 1;
        }

        (int length, byte low, byte high) = lead switch
        {
            >= 0xC2 and <= 0xDF => (2, (byte)0x80, (byte)0xBF),
            0xE0 => (3, (byte)0xA0, (byte)0xBF),
            >= 0xE1 and <= 0xEC or 0xEE or 0xEF => (3, (byte)0x80, (byte)0xBF),
            0xED => (3, (byte)0x80, (byte)0x9F),
            0xF0 => (4, (byte)0x90, (byte)0xBF),
            >= 0xF1 and <= 0xF3 => (4, (byte)0x80, (byte)0xBF),
            0xF4 => (4, (byte)0x80, (byte)0x8F),
            _ => (0, (byte)0, (byte)0),
        };
        if (length == 0)
        {
            codePoint = -1;
            return 0;
        }

        var value = lead & (0xFF >> (length + 1));
        for (var k = 1; k < length; k++)
        {
            var (min, max) = k == 1 ? (low, high) : ((byte)0x80, (byte)0xBF);
            if (k >= data.Length || data[k] < min || data[k] > max)
            {
                codePoint = -k;
                return 0;
            }
            value = (value << 6) | (data[k] & 0x3F);
        }

        codePoint = value;
        return length;
    }

    private static bool IsHidden(int codePoint) =>
        Rune.GetUnicodeCategory(new Rune(codePoint)) is UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate;
}
