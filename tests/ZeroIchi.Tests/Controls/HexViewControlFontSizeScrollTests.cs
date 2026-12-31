using Avalonia;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlFontSizeScrollTests : HexViewScrollTest
{
    private const int BytesPerLine = 16;

    [Theory]
    [InlineData(13, 14, 0x200)]
    [InlineData(13, 20, 0x200)]
    [InlineData(20, 13, 0x200)]
    [InlineData(13, 8, 0x200)]
    [InlineData(13, 14, 0xC00)]
    [InlineData(13, 20, 0xC00)]
    [InlineData(20, 13, 0xC00)]
    [InlineData(13, 8, 0xC00)]
    public Task VisibleCursor_StaysAtTheSameHeight(double from, double to, int row) => RunAsync(BytesPerLine, editor =>
    {
        editor.FontSize = from;
        editor.Cursor = row * BytesPerLine + 4;
        var height = 5 * editor.RowHeight;
        editor.Offset = new Vector(0, row * editor.RowHeight - height);

        editor.FontSize = to;

        Assert.Equal(height, row * editor.RowHeight - editor.Offset.Y, 3);
        Assert.Equal(row * BytesPerLine + 4, editor.Cursor);
    });

    [Theory]
    [InlineData(13, 14, 0x200)]
    [InlineData(13, 20, 0x200)]
    [InlineData(20, 13, 0x200)]
    [InlineData(13, 8, 0x200)]
    [InlineData(13, 14, 0xC00)]
    [InlineData(13, 20, 0xC00)]
    [InlineData(20, 13, 0xC00)]
    [InlineData(13, 8, 0xC00)]
    public Task HiddenCursor_KeepsTheFirstRow(double from, double to, int row) => RunAsync(BytesPerLine, editor =>
    {
        editor.FontSize = from;
        editor.Offset = new Vector(0, (row + 0.25) * editor.RowHeight);

        editor.FontSize = to;

        Assert.Equal(row + 0.25, editor.Offset.Y / editor.RowHeight, 3);
        Assert.Equal(0, editor.Cursor);
    });

    [Fact]
    public Task BottomRowCursor_StaysFullyVisible() => RunAsync(BytesPerLine, editor =>
    {
        editor.Cursor = 0x8000;

        editor.FontSize = 32;

        var rowBottom = editor.DataTop + (0x800 + 1) * editor.RowHeight - editor.Offset.Y;
        Assert.Equal(editor.Viewport.Height, rowBottom, 3);
    });

    [Fact]
    public Task AtTheEnd_DoesNotScrollPastTheEnd() => RunAsync(BytesPerLine, editor =>
    {
        editor.FontSize = 20;
        editor.Cursor = FileLength;

        editor.FontSize = 8;

        Assert.Equal(editor.MaxOffsetY, editor.Offset.Y, 3);
        Assert.True(editor.View.IsCursorRowVisible);
    });

    [Fact]
    public Task CursorOnAHiddenColumn_IsScrolledIntoView() => RunAsync(BytesPerLine, editor =>
    {
        editor.Cursor = 0x0F;
        Assert.Equal(0, editor.Offset.X);

        editor.FontSize = 32;

        var cellRight = editor.View.AsciiStartX - 12 - editor.CharWidth;
        Assert.Equal(cellRight - editor.Viewport.Width, editor.Offset.X, 3);
    }, width: 1100);

    [Theory]
    [InlineData(26, 27, 0x200)]
    [InlineData(26, 32, 0x200)]
    [InlineData(32, 30, 0x200)]
    [InlineData(26, 27, 0)]
    [InlineData(26, 32, 0)]
    [InlineData(32, 30, 0)]
    public Task CursorScrolledOffSideways_KeepsTheFirstColumn(double from, double to, int cursorRow) => RunAsync(BytesPerLine, editor =>
    {
        editor.FontSize = from;
        editor.Cursor = cursorRow * BytesPerLine;
        editor.Offset = new Vector(10.5 * editor.CharWidth, (0x200 - 5) * editor.RowHeight);
        Assert.Equal(10.5, editor.Offset.X / editor.CharWidth, 3);

        editor.FontSize = to;

        Assert.Equal(10.5, editor.Offset.X / editor.CharWidth, 3);
    }, width: 900);

    [Fact]
    public Task SmallerText_ClampsTheHorizontalOffset() => RunAsync(BytesPerLine, editor =>
    {
        editor.FontSize = 32;
        editor.Offset = new Vector(editor.MaxOffsetX, 0x200 * editor.RowHeight);
        Assert.True(editor.Offset.X > 0);

        editor.FontSize = 8;

        Assert.InRange(editor.Offset.X, 0, editor.MaxOffsetX);
        Assert.Equal(0x200 * editor.RowHeight, editor.Offset.Y, 3);
    }, width: 900);

    [Fact]
    public Task GoingBack_RestoresThePosition() => RunAsync(BytesPerLine, editor =>
    {
        editor.Cursor = 0x2004;
        editor.Offset = new Vector(0, (0x200 - 5) * editor.RowHeight);
        var offset = editor.Offset;

        for (var size = 14; size <= 20; size++)
            editor.FontSize = size;
        for (var size = 19; size >= 13; size--)
            editor.FontSize = size;

        Assert.Equal(offset.Y, editor.Offset.Y, 3);
    });
}
