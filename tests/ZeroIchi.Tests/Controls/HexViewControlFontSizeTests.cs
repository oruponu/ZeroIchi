using Avalonia.Media;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlFontSizeTests : HexViewDrawingTest
{
    private const double RobotoMonoAdvance = 1229.0 / 2048;

    private static readonly byte[] TwoByteCharacter = [0xC3, 0xA9, .. Enumerable.Repeat((byte)'a', 0x3E)];

    private static GlyphRunDrawing[] Runs(Editor editor) =>
        [.. Groups(editor.Draw()).SelectMany(g => g.Children).OfType<GlyphRunDrawing>()];

    [Theory]
    [InlineData(8, 15)]
    [InlineData(13, 22)]
    [InlineData(16, 26)]
    [InlineData(32, 47)]
    public Task Rows_FollowTheFontSize(double fontSize, double rowHeight) => RunAsync(TextColumnEncoding.Ascii, editor =>
    {
        editor.Select(0);
        editor.FontSize = fontSize;

        var first = editor.CellAt(0).Hex;
        Assert.Equal(rowHeight, first.Height, 0.01);
        Assert.Equal(rowHeight, editor.CellAt(0x10).Hex.Y - first.Y, 0.01);
    });

    [Theory]
    [InlineData(8)]
    [InlineData(13)]
    [InlineData(20)]
    [InlineData(32)]
    public Task Click_SelectsTheByteUnderThePointer(double fontSize) => RunAsync(TextColumnEncoding.Ascii, editor =>
    {
        editor.Select(0);
        editor.FontSize = fontSize;
        foreach (var offset in new[] { 0, 7, 8, 15, 0x21 })
        {
            var cell = editor.CellAt(offset);
            editor.Click(cell.Hex.Center);
            Assert.Equal(offset, editor.Cursor);
            editor.Select(OtherRow);
            editor.Click(cell.Text.Center);
            Assert.Equal(offset, editor.Cursor);
        }
    }, width: 3400);

    [Fact]
    public Task AllText_UsesTheFontSize() => RunAsync(TextColumnEncoding.Utf8, editor =>
    {
        editor.Select(0);
        editor.FontSize = 20;

        var runs = Runs(editor);
        Assert.NotEmpty(runs);
        Assert.All(runs, run => Assert.Equal(20, run.GlyphRun!.FontRenderingEmSize));
    }, TwoByteCharacter);

    [Fact]
    public Task Utf8Character_IsCenteredOverItsBytesAtEverySize() => RunAsync(TextColumnEncoding.Utf8, editor =>
    {
        foreach (var fontSize in new double[] { 13, 26, 8 })
        {
            editor.Select(0);
            editor.FontSize = fontSize;

            var bytes = editor.CellAt(0).Text.Union(editor.CellAt(1).Text);
            var run = Runs(editor).Single(r => r.GlyphRun!.Characters.ToString().StartsWith('é')).GlyphRun!;
            Assert.Equal(bytes.Center.X, run.BaselineOrigin.X + fontSize * RobotoMonoAdvance / 2, 0.01);
        }
    }, TwoByteCharacter);
}
