using Avalonia;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlBytesPerLineScrollTests : HexViewScrollTest
{
    [Theory]
    [InlineData(16, 8, 0x2000)]
    [InlineData(16, 32, 0x2000)]
    [InlineData(32, 8, 0x2000)]
    [InlineData(8, 32, 0x2000)]
    [InlineData(16, 32, 0xC000)]
    [InlineData(8, 32, 0xC000)]
    public Task VisibleCursor_StaysAtTheSameHeight(int from, int to, int row) => RunAsync(from, editor =>
    {
        editor.Cursor = row + 4;
        editor.Offset = new Vector(0, (row / from - 5) * editor.RowHeight);

        editor.Switch(to);

        Assert.Equal((row / to - 5) * editor.RowHeight, editor.Offset.Y, 3);
        Assert.Equal(row + 4, editor.Cursor);
    });

    [Theory]
    [InlineData(16, 8, 0x2000)]
    [InlineData(16, 32, 0x2000)]
    [InlineData(32, 8, 0x2000)]
    [InlineData(8, 32, 0x2000)]
    [InlineData(16, 32, 0xC000)]
    [InlineData(8, 32, 0xC000)]
    public Task HiddenCursor_KeepsTheFirstRow(int from, int to, int row) => RunAsync(from, editor =>
    {
        editor.Offset = new Vector(0, row / from * editor.RowHeight + 7);

        editor.Switch(to);

        Assert.Equal(row / to * editor.RowHeight + 7, editor.Offset.Y, 3);
        Assert.Equal(0, editor.Cursor);
    });

    [Fact]
    public Task AtTheEnd_DoesNotScrollPastTheEnd() => RunAsync(8, editor =>
    {
        editor.Cursor = FileLength;

        editor.Switch(32);

        Assert.Equal(editor.MaxOffsetY, editor.Offset.Y, 3);
        Assert.True(editor.View.IsCursorRowVisible);
    });

    [Fact]
    public Task NearTheStart_StaysAtTheTop() => RunAsync(8, editor =>
    {
        editor.Cursor = 0x20;

        editor.Switch(32);

        Assert.Equal(0, editor.Offset.Y);
        Assert.True(editor.View.IsCursorRowVisible);
    });

    [Fact]
    public Task CursorOnAHiddenColumn_IsScrolledIntoView() => RunAsync(8, editor =>
    {
        editor.Cursor = 0x1F;
        Assert.Equal(0, editor.Offset.X);

        editor.Switch(32);

        var cellRight = editor.View.AsciiStartX - 12 - editor.CharWidth;
        Assert.Equal(cellRight - editor.Viewport.Width, editor.Offset.X, 3);
    }, width: 900);

    [Fact]
    public Task NarrowerRows_ClampOnlyTheHorizontalOffset() => RunAsync(32, editor =>
    {
        editor.Cursor = 0x8000;
        editor.Offset = new Vector(editor.MaxOffsetX, 0x2000 / 32 * editor.RowHeight);
        Assert.True(editor.Offset.X > 0);

        editor.Switch(8);

        Assert.InRange(editor.Offset.X, 0, editor.MaxOffsetX);
        Assert.Equal(0x2000 / 8 * editor.RowHeight, editor.Offset.Y, 3);
    }, width: 900);

    [Fact]
    public Task BottomRowCursor_StaysAboveTheHorizontalScrollBar() => RunAsync(16, editor =>
    {
        editor.Cursor = 0x8000;
        var viewportHeight = editor.Viewport.Height;

        editor.Switch(32);

        Assert.True(editor.Viewport.Height < viewportHeight);
        var rowBottom = editor.DataTop + (0x8000 / 32 + 1) * editor.RowHeight - editor.Offset.Y;
        Assert.InRange(rowBottom, 0, editor.Viewport.Height);
    });
}
