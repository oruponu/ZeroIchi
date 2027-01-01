using System;

namespace ZeroIchi.Models.Text;

public enum TextColumnItemKind : byte
{
    Dot,
    Glyph,
    Underline,
}

// Column and Span count cells within the row; CodePoint is 0 for Dot and Underline
public readonly record struct TextColumnItem(TextColumnItemKind Kind, int Column, int Span, int CodePoint);

public static class TextColumnLayout
{
    // items needs room for 2 * row.Length; the result is ordered by Column, with Underline before Glyph
    public static int Layout(ReadOnlySpan<TextCell> row, Func<int, bool> canDraw, Span<TextColumnItem> items)
    {
        var count = 0;
        var col = 0;
        while (col < row.Length)
        {
            var cell = row[col];
            switch (cell.Kind)
            {
                case TextCellKind.Single when cell.CodePoint < 0x80 || canDraw(cell.CodePoint):
                    items[count++] = new TextColumnItem(TextColumnItemKind.Glyph, col, 1, cell.CodePoint);
                    col++;
                    continue;
                case TextCellKind.Single or TextCellKind.Dot:
                    items[count++] = new TextColumnItem(TextColumnItemKind.Dot, col, 1, 0);
                    col++;
                    continue;
            }

            var span = Math.Min(cell.Length - cell.Index, row.Length - col);
            if (!canDraw(cell.CodePoint))
            {
                for (var k = 0; k < span; k++)
                    items[count++] = new TextColumnItem(TextColumnItemKind.Dot, col + k, 1, 0);
            }
            else
            {
                items[count++] = new TextColumnItem(TextColumnItemKind.Underline, col, span, 0);
                if (cell.Kind == TextCellKind.Lead)
                    items[count++] = new TextColumnItem(TextColumnItemKind.Glyph, col, span, cell.CodePoint);
            }
            col += span;
        }
        return count;
    }
}
