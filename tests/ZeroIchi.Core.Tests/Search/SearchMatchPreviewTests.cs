using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Search;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Search;

public sealed class SearchMatchPreviewTests
{
    [Theory]
    [InlineData(8, 3, "45 46 47 48 ", "49 4A 4B", " 4C 4D 4E 4F 50 51 52 53 54", "EFGH", "IJK", "LMNOPQRST")]
    [InlineData(1, 3, "         41 ", "42 43 44", " 45 46 47 48 49 4A 4B 4C 4D", "A", "BCD", "EFGHIJKLM")]
    [InlineData(0, 3, "            ", "41 42 43", " 44 45 46 47 48 49 4A 4B 4C", "", "ABC", "DEFGHIJKL")]
    [InlineData(24, 2, "55 56 57 58 ", "59 5A", "                              ", "UVWX", "YZ", "")]
    [InlineData(4, 20, "41 42 43 44 ", "45 46 47 48 49 4A 4B 4C 4D 4E 4F 50", "", "ABCD", "EFGHIJKLMNOP", "")]
    public void Read_SplitsTheBytesAroundTheMatch(long offset, int matchLength, string hexBefore, string hexMatch,
        string hexAfter, string textBefore, string textMatch, string textAfter)
    {
        var buffer = new ArrayByteBuffer("ABCDEFGHIJKLMNOPQRSTUVWXYZ"u8.ToArray());

        var preview = SearchMatchPreview.Read(buffer, offset, matchLength, TextColumnEncoding.Ascii);

        Assert.Equal(new SearchMatchPreview(hexBefore, hexMatch, hexAfter, textBefore, textMatch, textAfter), preview);
        Assert.Equal(47, preview.HexBefore.Length + preview.HexMatch.Length + preview.HexAfter.Length);
    }

    [Theory]
    [InlineData(new byte[] { 0x01, 0x71, 0x67, 0xAC, 0x4E, 0xFD, 0x90 }, 1, 4, TextColumnEncoding.Utf16Le, ".", "東京", "都")]
    [InlineData(new byte[] { 0x01, 0x67, 0x71, 0x4E, 0xAC, 0x90, 0xFD }, 1, 4, TextColumnEncoding.Utf16Be, ".", "東京", "都")]
    [InlineData(new byte[] { 0x00, 0x00, 0x71, 0x67, 0xAC, 0x4E, 0xFD, 0x90 }, 2, 4, TextColumnEncoding.Utf16Le, "..", "東京", "都")]
    [InlineData(new byte[] { 0x93, 0x8C, 0x8B, 0x9E, 0x93, 0x73 }, 0, 4, TextColumnEncoding.ShiftJis, "", "東京", "都")]
    [InlineData(new byte[] { 0x61, 0xE3, 0x81, 0x82, 0x62 }, 1, 3, TextColumnEncoding.Ascii, "a", "あ", "b")]
    [InlineData(new byte[] { 0x61, 0xE3, 0x81, 0x82, 0x62 }, 2, 1, TextColumnEncoding.Utf8, "aあ", "", "b")]
    public void Read_DecodesTheText(byte[] data, long offset, int matchLength, TextColumnEncoding encoding,
        string textBefore, string textMatch, string textAfter)
    {
        var preview = SearchMatchPreview.Read(new ArrayByteBuffer(data), offset, matchLength, encoding);

        Assert.Equal((textBefore, textMatch, textAfter), (preview.TextBefore, preview.TextMatch, preview.TextAfter));
    }
}
