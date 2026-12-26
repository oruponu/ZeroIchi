using Avalonia;
using Avalonia.Media;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlModifiedUnderlineTests : HexViewDrawingTest
{
    private static readonly Color ModifiedColor = Color.Parse("#FF994F");

    private static bool IsUnderline(Drawing drawing) =>
        drawing is GeometryDrawing { Brush: ISolidColorBrush brush } && brush.Color == ModifiedColor;

    private static Rect Below(Rect first, Rect last) =>
        new(first.X + 2, first.Bottom - 3, last.Right - first.X - 4, 2);

    [Theory]
    [InlineData(TextColumnEncoding.Ascii)]
    [InlineData(TextColumnEncoding.Utf8)]
    public Task ModifiedByte_IsUnderlinedInBothColumns(TextColumnEncoding encoding) => RunAsync(encoding, editor =>
    {
        var cell = editor.CellAt(0x12);

        editor.Edit(0x12);

        AssertRects([Below(cell.Hex, cell.Hex), Below(cell.Text, cell.Text)], editor.RectsOf(ModifiedColor));
    });

    [Fact]
    public Task AdjacentModifiedBytes_ShareAnUnderline() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x12);
        var last = editor.CellAt(0x13);

        editor.Edit(0x12);
        editor.Edit(0x13);

        AssertRects([Below(first.Hex, last.Hex), Below(first.Text, last.Text)], editor.RectsOf(ModifiedColor));
    });

    [Fact]
    public Task SeparateModifiedBytes_HaveTheirOwnUnderlines() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x12);
        var last = editor.CellAt(0x14);

        editor.Edit(0x12);
        editor.Edit(0x14);

        AssertRects(
            [Below(first.Hex, first.Hex), Below(last.Hex, last.Hex), Below(first.Text, first.Text), Below(last.Text, last.Text)],
            editor.RectsOf(ModifiedColor));
    });

    [Fact]
    public Task ModifiedBytesAroundTheMiddleOfTheRow_AreSplitOnlyInTheHexColumn() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x17);
        var last = editor.CellAt(0x18);

        editor.Edit(0x17);
        editor.Edit(0x18);

        AssertRects(
            [Below(first.Hex, first.Hex), Below(last.Hex, last.Hex), Below(first.Text, last.Text)],
            editor.RectsOf(ModifiedColor));
    });

    [Fact]
    public Task ModifiedBytesAcrossRows_AreUnderlinedOnEachRow() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x1F);
        var last = editor.CellAt(0x20);

        editor.Edit(0x1F);
        editor.Edit(0x20);

        AssertRects(
            [Below(first.Hex, first.Hex), Below(first.Text, first.Text), Below(last.Hex, last.Hex), Below(last.Text, last.Text)],
            editor.RectsOf(ModifiedColor));
    });

    [Theory]
    [InlineData(0x12, 0, 0)]
    [InlineData(0x14, 0x11, 4)]
    public Task Underline_IsDrawnOverTheCursorAndTheSelection(long cursor, long start, long length) => RunAsync(editor =>
    {
        editor.Edit(0x12);
        editor.Select(cursor, start, length);

        var fills = editor.Fills();

        var underlines = fills.Where(f => f.Color == ModifiedColor).ToArray();
        Assert.Equal(2, underlines.Length);
        foreach (var underline in underlines)
        {
            var index = fills.IndexOf(underline);
            Assert.Contains(fills.Take(index),
                f => (f.Color == CursorColor || f.Color == SelectionColor) && f.Bounds.Contains(underline.Bounds));
            Assert.DoesNotContain(fills.Skip(index + 1), f => f.Bounds.Intersects(underline.Bounds));
        }
    });

    [Theory]
    [InlineData(TextColumnEncoding.Ascii)]
    [InlineData(TextColumnEncoding.Utf8)]
    public Task Underline_IsDrawnAfterTheText(TextColumnEncoding encoding) => RunAsync(encoding, editor =>
    {
        editor.Edit(0x3F);

        var rows = Assert.Single(Groups(editor.Draw()), g => g.Children.Any(IsUnderline)).Children;

        Assert.Contains(rows, d => d is GlyphRunDrawing);
        Assert.All(rows.TakeLast(2), d => Assert.True(IsUnderline(d)));
    });

    [Fact]
    public Task ModifyingAByte_AddsNothingButTheUnderlines() => RunAsync(editor =>
    {
        var before = editor.Fills();

        editor.Edit(0x12);

        var after = editor.Fills();
        Assert.Contains(after, f => f.Color == ModifiedColor);
        Assert.Equal(before, after.Where(f => f.Color != ModifiedColor));
    });
}
