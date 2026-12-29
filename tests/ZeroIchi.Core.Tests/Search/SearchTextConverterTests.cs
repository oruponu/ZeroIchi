using ZeroIchi.Models.Search;

namespace ZeroIchi.Tests.Search;

public sealed class SearchTextConverterTests
{
    [Theory]
    [InlineData("WAVE", "57 41 56 45")]
    [InlineData("A", "41")]
    [InlineData("あ", "E3 81 82")]
    [InlineData("", "")]
    public void ToHex_FormatsTheUtf8Bytes(string text, string expected)
    {
        Assert.Equal(expected, SearchTextConverter.ToHex(text));
    }

    [Theory]
    [InlineData("57 41 56 45", "WAVE")]
    [InlineData("6d 6f 6f 76", "moov")]
    [InlineData("E3 81 82", "あ")]
    [InlineData(" 57  41 ", "WA")]
    [InlineData("66 6D 74 20", "fmt ")]
    public void ToUtf8_DecodesSpacedHexPairs(string hexText, string expected)
    {
        Assert.Equal(expected, SearchTextConverter.ToUtf8(hexText));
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
    public void ToUtf8_KeepsTextThatIsNotSpacedHexPairs(string text)
    {
        Assert.Equal(text, SearchTextConverter.ToUtf8(text));
    }

    [Theory]
    [InlineData("FF D8")]
    [InlineData("E3 81")]
    [InlineData("57 41 FF")]
    [InlineData("00 00")]
    [InlineData("41 0A")]
    [InlineData("41 7F")]
    [InlineData("EF BB BF")]
    [InlineData("20 20")]
    [InlineData("E3 80 80")]
    public void ToUtf8_KeepsBytesThatAreNotVisibleText(string hexText)
    {
        Assert.Equal(hexText, SearchTextConverter.ToUtf8(hexText));
    }
}
