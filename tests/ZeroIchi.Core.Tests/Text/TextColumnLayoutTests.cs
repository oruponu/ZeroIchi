using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Text;

public sealed class TextColumnLayoutTests
{
    private static TextColumnItem[] Layout(ReadOnlySpan<TextCell> row, Func<int, bool> canDraw)
    {
        var items = new TextColumnItem[row.Length * 2];
        var count = TextColumnLayout.Layout(row, canDraw, items);
        return items[..count];
    }

    private static TextCell[] Decode(byte[] data, int start, int count)
    {
        var cells = new TextCell[count];
        Utf8TextDecoder.Decode(data, start, cells);
        return cells;
    }

    private static TextColumnItem Glyph(int column, int span, int codePoint) =>
        new(TextColumnItemKind.Glyph, column, span, codePoint);

    private static TextColumnItem Dot(int column) => new(TextColumnItemKind.Dot, column, 1, 0);

    private static TextColumnItem Underline(int column, int span) =>
        new(TextColumnItemKind.Underline, column, span, 0);

    [Fact]
    public void Layout_SingleAndDot()
    {
        Assert.Equal([Glyph(0, 1, 'A'), Dot(1)], Layout(Decode([0x41, 0x00], 0, 2), _ => true));
    }

    [Fact]
    public void Layout_MultibyteCharacter_IsCenteredOverItsCellsWithAnUnderline()
    {
        Assert.Equal([Underline(0, 3), Glyph(0, 3, 0x3042)], Layout(Decode([0xE3, 0x81, 0x82], 0, 3), _ => true));
    }

    [Fact]
    public void Layout_CharacterCrossingRowEnd_DrawsInTheRemainingCells()
    {
        byte[] data = [.. Enumerable.Repeat((byte)0x41, 15), 0xE3, 0x81, 0x82];

        var items = Layout(Decode(data, 0, 16), _ => true);

        Assert.Equal([Underline(15, 1), Glyph(15, 1, 0x3042)], items[^2..]);
    }

    [Fact]
    public void Layout_ContinuationAtRowStart_DrawsOnlyTheUnderline()
    {
        Assert.Equal([Underline(0, 2), Glyph(2, 1, 'A')], Layout(Decode([0xE3, 0x81, 0x82, 0x41], 1, 3), _ => true));
    }

    [Fact]
    public void Layout_UndrawableCharacter_IsDotsWithoutUnderline()
    {
        var items = Layout(Decode([0xF0, 0x9F, 0x98, 0x80], 0, 4), cp => cp != 0x1F600);

        Assert.Equal([Dot(0), Dot(1), Dot(2), Dot(3)], items);
    }

    [Fact]
    public void Layout_UndrawableContinuationAtRowStart_IsDots()
    {
        var items = Layout(Decode([0xF0, 0x9F, 0x98, 0x80], 2, 2), cp => cp != 0x1F600);

        Assert.Equal([Dot(0), Dot(1)], items);
    }

    [Fact]
    public void Layout_AsciiIgnoresCanDraw()
    {
        Assert.Equal([Glyph(0, 1, 'A')], Layout(Decode([0x41], 0, 1), _ => false));
    }

    [Fact]
    public void Layout_HalfWidthKatakana_HasNoUnderline()
    {
        var cells = new TextCell[1];
        ShiftJisTextDecoder.Decode([0xB1], 0, cells);

        Assert.Equal([Glyph(0, 1, 'ｱ')], Layout(cells, _ => true));
        Assert.Equal([Dot(0)], Layout(cells, _ => false));
    }

    [Fact]
    public void Layout_AsksCanDrawOncePerCharacter()
    {
        var asked = 0;

        Layout(Decode([0xE3, 0x81, 0x82], 0, 3), _ =>
        {
            asked++;
            return true;
        });

        Assert.Equal(1, asked);
    }
}
