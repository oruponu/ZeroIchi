using System;
using System.Globalization;
using System.Text;

namespace ZeroIchi.Models.Text;

// Cells outside the span are skipped, so a character may start before it or end after it
internal static class TextCellWriter
{
    private static readonly TextCell Dot = new(TextCellKind.Dot, 0, 1, 0);

    public static void WriteDots(Span<TextCell> cells, int index, int count)
    {
        for (var k = 0; k < count; k++)
            Write(cells, index + k, Dot);
    }

    public static void WriteSingle(Span<TextCell> cells, int index, int codePoint) =>
        Write(cells, index, new TextCell(TextCellKind.Single, codePoint, 1, 0));

    public static void WriteCharacter(Span<TextCell> cells, int index, int codePoint, int length)
    {
        if (!IsVisible(codePoint))
        {
            WriteDots(cells, index, length);
            return;
        }

        for (var k = 0; k < length; k++)
        {
            var kind = k == 0 ? TextCellKind.Lead : TextCellKind.Continuation;
            Write(cells, index + k, new TextCell(kind, codePoint, (byte)length, (byte)k));
        }
    }

    private static bool IsVisible(int codePoint) =>
        Rune.GetUnicodeCategory(new Rune(codePoint)) is not (UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate);

    private static void Write(Span<TextCell> cells, int index, TextCell cell)
    {
        if ((uint)index < (uint)cells.Length)
            cells[index] = cell;
    }
}
