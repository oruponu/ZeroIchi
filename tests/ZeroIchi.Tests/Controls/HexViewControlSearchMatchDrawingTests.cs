using Avalonia;
using Avalonia.Media;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlSearchMatchDrawingTests : HexViewDrawingTest
{
    private static readonly Color LineColor = Color.Parse("#FFDC58");
    private static readonly Color MatchColor = Color.Parse("#685221");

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

    [Fact]
    public Task OverlappingMatches_AreFilledOnce() => RunAsync(editor =>
    {
        var first = editor.CellAt(0x12);
        var last = editor.CellAt(0x15);

        editor.SetMatches(2, 0x12, 0x12, 0x13, 0x14);

        AssertRects([first.Hex.Union(last.Hex), first.Text.Union(last.Text)], editor.RectsOf(MatchColor));
    });

    [Fact]
    public Task MatchAroundTheMiddleOfTheRow_IsSplitOnlyInTheHexColumn() => RunAsync(editor =>
    {
        var cells = Enumerable.Range(0x16, 4).Select(i => editor.CellAt(i)).ToArray();

        editor.SetMatches(4, 0x16, 0x16);

        AssertRects(
            [
                cells[0].Hex.Union(cells[1].Hex), cells[2].Hex.Union(cells[3].Hex),
                cells[0].Text.Union(cells[3].Text),
            ],
            editor.RectsOf(MatchColor));
    });

    [Fact]
    public Task MatchAcrossRows_FillsEachRow() => RunAsync(editor =>
    {
        var cells = Enumerable.Range(0, 0x30).Select(i => editor.CellAt(i)).ToArray();

        editor.SetMatches(0x22, 0x0E, 0x0E);

        AssertRects(
            [
                cells[0x0E].Hex.Union(cells[0x0F].Hex), cells[0x0E].Text.Union(cells[0x0F].Text),
                cells[0x10].Hex.Union(cells[0x17].Hex), cells[0x18].Hex.Union(cells[0x1F].Hex),
                cells[0x10].Text.Union(cells[0x1F].Text),
                cells[0x20].Hex.Union(cells[0x27].Hex), cells[0x28].Hex.Union(cells[0x2F].Hex),
                cells[0x20].Text.Union(cells[0x2F].Text),
            ],
            editor.RectsOf(MatchColor));
    });

    [Fact]
    public Task SelectedBytes_HaveNoMatchBackground() => RunAsync(editor =>
    {
        var rest = editor.CellAt(0x14);

        editor.SetMatches(2, 0x12, 0x12, 0x13);
        editor.Select(0x12, 0x12, 2);

        AssertRects([rest.Hex, rest.Text], editor.RectsOf(MatchColor));
    });

    [Fact]
    public Task CursorOnAMatch_ReplacesTheBackground() => RunAsync(editor =>
    {
        var rest = editor.CellAt(0x16);

        editor.SetMatches(2, 0x12, 0x15);
        editor.Select(0x15);

        AssertRects([rest.Hex, rest.Text], editor.RectsOf(MatchColor));
    });

    [Theory]
    [InlineData(TextColumnEncoding.Ascii, 0)]
    [InlineData(TextColumnEncoding.Ascii, 2)]
    [InlineData(TextColumnEncoding.Utf8, 0)]
    [InlineData(TextColumnEncoding.Utf8, 2)]
    public Task MatchedText_IsGoldInBothColumns(TextColumnEncoding encoding, long selectionLength) => RunAsync(encoding, editor =>
    {
        editor.SetMatches(2, 0x12, 0x12, 0x13);
        if (selectionLength > 0) editor.Select(0x12, 0x12, selectionLength);

        var runs = Groups(editor.Draw()).SelectMany(g => g.Children).OfType<GlyphRunDrawing>().ToArray();

        Assert.Equal(["424344", "BCD"], TextOf(runs, Color.Parse("#FFE090")));
        Assert.Contains("@AEFGHIJKLMNO", TextOf(runs, Color.Parse("#D4D4D4")));
    }, [.. Enumerable.Range(0x30, 0x40).Select(b => (byte)b)]);

    private static string[] TextOf(GlyphRunDrawing[] runs, Color color) =>
        [.. runs.Where(r => ((ISolidColorBrush)r.Foreground!).Color == color).Select(r => r.GlyphRun!.Characters.ToString())];
}
