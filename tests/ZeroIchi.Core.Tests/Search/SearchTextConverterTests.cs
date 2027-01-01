using ZeroIchi.Models.Search;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Search;

public sealed class SearchTextConverterTests
{
    [Theory]
    [InlineData(TextColumnEncoding.Ascii, "東京", "E69DB1E4BAAC")]
    [InlineData(TextColumnEncoding.Utf8, "東京", "E69DB1E4BAAC")]
    [InlineData(TextColumnEncoding.ShiftJis, "東京", "938C8B9E")]
    [InlineData(TextColumnEncoding.Utf16Le, "東京", "7167AC4E")]
    [InlineData(TextColumnEncoding.Utf16Be, "東京", "67714EAC")]
    [InlineData(TextColumnEncoding.ShiftJis, "Aｱ髙", "41B1FBFC")]
    [InlineData(TextColumnEncoding.Utf16Le, "🗼", "3DD8FCDD")]
    public void ToBytes_UsesTheEncoding(TextColumnEncoding encoding, string text, string expected)
    {
        Assert.Equal(expected, Convert.ToHexString(SearchTextConverter.ToBytes(text, encoding)!));
    }

    [Theory]
    [InlineData("〜−‖—¢£¬", "8160817C8161815C8191819281CA")]
    [InlineData("～－∥―￠￡￢", "8160817C8161815C8191819281CA")]
    [InlineData("¥‾", "5C7E")]
    public void ToBytes_ShiftJis_AcceptsBothFormsOfTheSymbolsThatCodePage932MapsDifferently(string text, string expected)
    {
        Assert.Equal(expected, Convert.ToHexString(SearchTextConverter.ToBytes(text, TextColumnEncoding.ShiftJis)!));
    }

    [Theory]
    [InlineData(TextColumnEncoding.ShiftJis, "caf\u00E9")]
    [InlineData(TextColumnEncoding.ShiftJis, "東京🗼")]
    public void ToBytes_CharacterTheEncodingLacks_ReturnsNull(TextColumnEncoding encoding, string text)
    {
        Assert.Null(SearchTextConverter.ToBytes(text, encoding));
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8)]
    [InlineData(TextColumnEncoding.Utf16Le)]
    public void ToBytes_LoneSurrogate_ReturnsNull(TextColumnEncoding encoding)
    {
        Assert.Null(SearchTextConverter.ToBytes("\uD83D", encoding));
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8, "WAVE", "57 41 56 45")]
    [InlineData(TextColumnEncoding.Utf8, "A", "41")]
    [InlineData(TextColumnEncoding.Utf8, "あ", "E3 81 82")]
    [InlineData(TextColumnEncoding.Utf8, "", "")]
    [InlineData(TextColumnEncoding.Ascii, "あ", "E3 81 82")]
    [InlineData(TextColumnEncoding.ShiftJis, "東京", "93 8C 8B 9E")]
    [InlineData(TextColumnEncoding.Utf16Le, "WA", "57 00 41 00")]
    [InlineData(TextColumnEncoding.Utf16Be, "WA", "00 57 00 41")]
    [InlineData(TextColumnEncoding.ShiftJis, "caf\u00E9", "caf\u00E9")]
    public void ToHex_FormatsTheBytesOfTheText(TextColumnEncoding encoding, string text, string expected)
    {
        Assert.Equal(expected, SearchTextConverter.ToHex(text, encoding));
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8, "57 41 56 45", "WAVE")]
    [InlineData(TextColumnEncoding.Utf8, "6d 6f 6f 76", "moov")]
    [InlineData(TextColumnEncoding.Utf8, "E3 81 82", "あ")]
    [InlineData(TextColumnEncoding.Utf8, " 57  41 ", "WA")]
    [InlineData(TextColumnEncoding.Utf8, "66 6D 74 20", "fmt ")]
    [InlineData(TextColumnEncoding.Ascii, "E3 81 82", "あ")]
    [InlineData(TextColumnEncoding.ShiftJis, "93 8C 8B 9E", "東京")]
    [InlineData(TextColumnEncoding.ShiftJis, "B1 B2", "ｱｲ")]
    [InlineData(TextColumnEncoding.Utf16Le, "41 00", "A")]
    [InlineData(TextColumnEncoding.Utf16Be, "67 71 4E AC", "東京")]
    [InlineData(TextColumnEncoding.Utf16Le, "3D D8 FC DD", "🗼")]
    public void ToText_DecodesSpacedHexPairs(TextColumnEncoding encoding, string hexText, string expected)
    {
        Assert.Equal(expected, SearchTextConverter.ToText(hexText, encoding));
    }

    [Theory]
    [InlineData("")]
    [InlineData("41")]
    [InlineData("57415645")]
    [InlineData("2026")]
    [InlineData("5741 5645")]
    [InlineData("5 7")]
    [InlineData("57,41")]
    [InlineData("57-41")]
    [InlineData("5, 41")]
    [InlineData("0x57 0x41")]
    [InlineData("0x 41")]
    [InlineData("WA VE")]
    public void ToText_KeepsTextThatIsNotSpacedHexPairs(string text)
    {
        Assert.Equal(text, SearchTextConverter.ToText(text, TextColumnEncoding.Utf8));
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8, "FF D8")]
    [InlineData(TextColumnEncoding.Utf8, "E3 81")]
    [InlineData(TextColumnEncoding.Utf8, "57 41 FF")]
    [InlineData(TextColumnEncoding.Utf8, "00 00")]
    [InlineData(TextColumnEncoding.Utf8, "41 0A")]
    [InlineData(TextColumnEncoding.Utf8, "41 7F")]
    [InlineData(TextColumnEncoding.Utf8, "EF BB BF")]
    [InlineData(TextColumnEncoding.Utf8, "20 20")]
    [InlineData(TextColumnEncoding.Utf8, "E3 80 80")]
    [InlineData(TextColumnEncoding.ShiftJis, "41 82")]
    [InlineData(TextColumnEncoding.ShiftJis, "F0 40")]
    [InlineData(TextColumnEncoding.Utf16Le, "41 00 42")]
    [InlineData(TextColumnEncoding.Utf16Le, "FF FE")]
    [InlineData(TextColumnEncoding.Utf16Be, "00 20")]
    public void ToText_KeepsBytesThatAreNotVisibleText(TextColumnEncoding encoding, string hexText)
    {
        Assert.Equal(hexText, SearchTextConverter.ToText(hexText, encoding));
    }

    [Fact]
    public void ToText_BytesThatTheTextWouldNotFindAgain_AreKept()
    {
        Assert.Equal("EE E0", SearchTextConverter.ToText("EE E0", TextColumnEncoding.ShiftJis));
    }
}
