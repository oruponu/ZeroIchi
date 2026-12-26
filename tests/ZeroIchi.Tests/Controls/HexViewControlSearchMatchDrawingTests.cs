using Avalonia;
using Avalonia.Media;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlSearchMatchDrawingTests : HexViewDrawingTest
{
    private static readonly Color LineColor = Color.Parse("#FFDC58");

    private static Rect Above(Rect first, Rect last) =>
        new(first.X + 2, first.Y + 1, last.Right - first.X - 4, 2);

    [Theory]
    [InlineData(TextColumnEncoding.Ascii)]
    [InlineData(TextColumnEncoding.Utf8)]
    public Task CurrentMatch_KeepsTheLineWithoutASelection(TextColumnEncoding encoding) => RunAsync(encoding, editor =>
    {
        var first = editor.CellAt(0x12);
        var last = editor.CellAt(0x13);

        editor.SetMatches(2, 0x12, 0x12, 0x15);

        AssertRects([Above(first.Hex, last.Hex), Above(first.Text, last.Text)], editor.RectsOf(LineColor));
    });

    [Theory]
    [InlineData(0x14, 0x14, 2)]
    [InlineData(0x15, 0, 0)]
    public Task SelectionOrCursorOnAnotherMatch_HasTheLineOnlyOnTheMatch(long cursor, long start, long length) => RunAsync(editor =>
    {
        var first = editor.CellAt(0x12);
        var last = editor.CellAt(0x13);
        var other = editor.CellAt(0x15);

        editor.SetMatches(2, 0x12, 0x12, 0x15);
        editor.Select(cursor, start, length);

        AssertRects(
            [
                Above(first.Hex, last.Hex), Above(other.Hex, other.Hex),
                Above(first.Text, last.Text), Above(other.Text, other.Text),
            ],
            editor.RectsOf(LineColor));
    });

    [Fact]
    public Task NoCurrentMatch_HasNoLine() => RunAsync(editor =>
    {
        editor.SetMatches(2, -1, 0x00, 0x12);

        Assert.Empty(editor.RectsOf(LineColor));
    });

    [Fact]
    public Task CurrentMatchAcrossRows_HasALineOnEachRow() => RunAsync(editor =>
    {
        var cells = Enumerable.Range(0, 0x30).Select(i => editor.CellAt(i)).ToArray();

        editor.SetMatches(0x22, 0x0E, 0x0E);

        AssertRects(
            [
                Above(cells[0x0E].Hex, cells[0x0F].Hex), Above(cells[0x0E].Text, cells[0x0F].Text),
                Above(cells[0x10].Hex, cells[0x17].Hex), Above(cells[0x18].Hex, cells[0x1F].Hex),
                Above(cells[0x10].Text, cells[0x1F].Text),
                Above(cells[0x20].Hex, cells[0x27].Hex), Above(cells[0x28].Hex, cells[0x2F].Hex),
                Above(cells[0x20].Text, cells[0x2F].Text),
            ],
            editor.RectsOf(LineColor));
    });
}
