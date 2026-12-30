using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlBytesPerLineTests : HexViewDrawingTest
{
    private Task RunAsync(int bytesPerLine, Action<Editor> test, byte[]? content = null, double width = 1000) =>
        RunAsync(TextColumnEncoding.Ascii, test, content ?? new byte[0x80], bytesPerLine, width);

    [Theory]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    public Task FullRowSelection_FillsTheRowInGroupsOfEight(int bytesPerLine) => RunAsync(bytesPerLine, editor =>
    {
        var cells = Enumerable.Range(0, bytesPerLine).Select(i => editor.CellAt(i)).ToArray();

        editor.Select(bytesPerLine, 0, bytesPerLine);

        AssertRects(
            [.. cells.Chunk(8).Select(g => g[0].Hex.Union(g[^1].Hex)), cells[0].Text.Union(cells[^1].Text)],
            [.. editor.RectsOf(SelectionColor).Where(r => r.Y == cells[0].Hex.Y && r.X > 0)]);
    });

    [Theory]
    [InlineData(8)]
    [InlineData(12)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    public Task Click_SelectsTheByteUnderThePointer(int bytesPerLine) => RunAsync(bytesPerLine, editor =>
    {
        var cells = Enumerable.Range(0, bytesPerLine).Select(i => editor.CellAt(i)).ToArray();

        for (var i = 0; i < bytesPerLine; i++)
        {
            editor.Click(cells[i].Hex.Center);
            Assert.Equal(i, editor.Cursor);
            editor.Select(OtherRow);
            editor.Click(cells[i].Text.Center);
            Assert.Equal(i, editor.Cursor);
        }
    }, width: 3400);

    [Theory]
    [InlineData(16)]
    [InlineData(32)]
    public Task Click_BetweenGroups_SelectsTheByteOnTheLeft(int bytesPerLine) => RunAsync(bytesPerLine, editor =>
    {
        for (var i = 8; i < bytesPerLine; i += 8)
        {
            var left = editor.CellAt(i - 1).Hex;
            var right = editor.CellAt(i).Hex;

            editor.Click(new Point((left.Right + right.Left) / 2, left.Center.Y));

            Assert.Equal(i - 1, editor.Cursor);
        }
    }, width: 3400);

    [Theory]
    [InlineData(8, 0x40, 0x47, 0x3D, 0x4D)]
    [InlineData(12, 0x3C, 0x47, 0x39, 0x51)]
    [InlineData(32, 0x40, 0x5F, 0x25, 0x65)]
    public Task Keys_MoveByRow(int bytesPerLine, long home, long end, long up, long down) => RunAsync(bytesPerLine, editor =>
    {
        foreach (var (key, expected) in new[] { (Key.Home, home), (Key.End, end), (Key.Up, up), (Key.Down, down) })
        {
            editor.Select(0x45);
            editor.Press(key);
            Assert.Equal(expected, editor.Cursor);
        }
    });

    [Fact]
    public Task MatchAcrossRowsOf32_FillsEachRow() => RunAsync(32, editor =>
    {
        var cells = Enumerable.Range(0, 0x40).Select(i => editor.CellAt(i)).ToArray();

        editor.SetMatches(0x22, -1, 0x1E);
        editor.Select(0x50);

        AssertRects(
            [
                cells[0x1E].Hex.Union(cells[0x1F].Hex), cells[0x1E].Text.Union(cells[0x1F].Text),
                .. cells[0x20..0x40].Chunk(8).Select(g => g[0].Hex.Union(g[^1].Hex)),
                cells[0x20].Text.Union(cells[0x3F].Text),
            ],
            editor.RectsOf(MatchColor));
    }, new byte[0x60]);

    [Theory]
    [InlineData(TextColumnEncoding.Ascii, 8, "0001020304050607", "01234567")]
    [InlineData(TextColumnEncoding.Utf8, 8, "0001020304050607", "01234567")]
    [InlineData(TextColumnEncoding.Ascii, 32,
        "000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F", "0123456789:;<=>?@ABCDEFGHIJKLMNO")]
    [InlineData(TextColumnEncoding.Utf8, 32,
        "000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F", "0123456789:;<=>?@ABCDEFGHIJKLMNO")]
    public Task HeaderAndText_HaveOneCellPerByte(TextColumnEncoding encoding, int bytesPerLine, string header, string text) =>
        RunAsync(encoding, editor =>
        {
            var runs = Groups(editor.Draw()).SelectMany(g => g.Children).OfType<GlyphRunDrawing>().ToArray();

            Assert.Contains(header, TextOf(runs, Color.Parse("#B0B0B0")));
            Assert.Contains(text, TextOf(runs, Color.Parse("#D4D4D4")));
        }, [.. Enumerable.Range(0x30, 0x40).Select(b => (byte)b)], bytesPerLine);
}
