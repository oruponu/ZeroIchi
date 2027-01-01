using Avalonia.Media;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Controls;

[Collection(HeadlessTestApp.Collection)]
public sealed class HexViewControlTextColorTests : HexViewDrawingTest
{
    private static readonly Color TextColor = Color.Parse("#D4D4D4");

    [Theory]
    [InlineData(TextColumnEncoding.Utf16Be, new byte[] { 0x00, 0x7A, 0x00, 0x00 })]
    [InlineData(TextColumnEncoding.Utf16Le, new byte[] { 0x7A, 0x00, 0x00, 0x00 })]
    public Task CharacterWithAZeroByte_IsNotDimmed(TextColumnEncoding encoding, byte[] content) =>
        RunAsync(encoding, editor =>
        {
            var runs = Groups(editor.Draw()).SelectMany(g => g.Children).OfType<GlyphRunDrawing>().ToArray();

            Assert.Contains(TextOf(runs, TextColor), text => text.Contains('z'));
        }, content);
}
