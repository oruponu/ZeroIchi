using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Text;

public sealed class Utf8TextDecoderTests
{
    private static readonly TextCell D = new(TextCellKind.Dot, 0, 1, 0);

    private static TextCell[] DecodeAll(params byte[] data)
    {
        var cells = new TextCell[data.Length];
        Utf8TextDecoder.Decode(data, 0, cells);
        return cells;
    }

    private static TextCell Single(char c) => new(TextCellKind.Single, c, 1, 0);

    private static TextCell[] Character(int codePoint, int length)
    {
        var cells = new TextCell[length];
        cells[0] = new TextCell(TextCellKind.Lead, codePoint, (byte)length, 0);
        for (var i = 1; i < length; i++)
            cells[i] = new TextCell(TextCellKind.Continuation, codePoint, (byte)length, (byte)i);
        return cells;
    }

    [Fact]
    public void Decode_PrintableAscii_IsSingle()
    {
        Assert.Equal([Single('A'), Single(' '), Single('~')], DecodeAll(0x41, 0x20, 0x7E));
    }

    [Fact]
    public void Decode_ControlBytes_AreDots()
    {
        Assert.Equal([D, D, D], DecodeAll(0x00, 0x1F, 0x7F));
    }

    [Fact]
    public void Decode_TwoByteCharacter()
    {
        Assert.Equal(Character(0xE9, 2), DecodeAll(0xC3, 0xA9));
    }

    [Fact]
    public void Decode_ThreeByteCharacter()
    {
        Assert.Equal(Character(0x3042, 3), DecodeAll(0xE3, 0x81, 0x82));
    }

    [Fact]
    public void Decode_FourByteCharacter()
    {
        Assert.Equal(Character(0x1F600, 4), DecodeAll(0xF0, 0x9F, 0x98, 0x80));
    }

    [Fact]
    public void Decode_InvalidContinuation_RestartsAtTheFailingByte()
    {
        Assert.Equal([D, D, Single('A')], DecodeAll(0xE3, 0x81, 0x41));
    }

    [Fact]
    public void Decode_InvalidContinuation_NextCharacterStartsThere()
    {
        Assert.Equal([D, .. Character(0xA2, 2)], DecodeAll(0xE3, 0xC2, 0xA2));
    }

    [Fact]
    public void Decode_StrayContinuation_IsDot()
    {
        Assert.Equal([D, .. Character(0x3042, 3)], DecodeAll(0x80, 0xE3, 0x81, 0x82));
    }

    [Fact]
    public void Decode_Surrogate_IsDots()
    {
        Assert.Equal([D, D, D], DecodeAll(0xED, 0xA0, 0x80));
    }

    [Theory]
    [InlineData(new byte[] { 0xC0, 0xAF })]
    [InlineData(new byte[] { 0xE0, 0x80, 0x80 })]
    [InlineData(new byte[] { 0xF0, 0x80, 0x80, 0x80 })]
    public void Decode_Overlong_IsDots(byte[] data)
    {
        Assert.All(DecodeAll(data), cell => Assert.Equal(D, cell));
    }

    [Theory]
    [InlineData(new byte[] { 0xF4, 0x90, 0x80, 0x80 })]
    [InlineData(new byte[] { 0xF5, 0x80, 0x80, 0x80 })]
    public void Decode_AboveMaximum_IsDots(byte[] data)
    {
        Assert.All(DecodeAll(data), cell => Assert.Equal(D, cell));
    }

    [Fact]
    public void Decode_TruncatedAtTheEnd_IsDots()
    {
        Assert.Equal([D, D], DecodeAll(0xE3, 0x81));
    }

    [Theory]
    [InlineData(new byte[] { 0xC2, 0x85 })]
    [InlineData(new byte[] { 0xE2, 0x80, 0x8B })]
    [InlineData(new byte[] { 0xE2, 0x80, 0xAE })]
    [InlineData(new byte[] { 0xE2, 0x80, 0xA8 })]
    [InlineData(new byte[] { 0xEE, 0x80, 0x80 })]
    [InlineData(new byte[] { 0xCD, 0xB8 })]
    public void Decode_HiddenCharacters_AreDots(byte[] data)
    {
        Assert.All(DecodeAll(data), cell => Assert.Equal(D, cell));
    }

    [Fact]
    public void Decode_StartingInsideACharacter_MarksTheRestAsContinuation()
    {
        var cells = new TextCell[3];

        Utf8TextDecoder.Decode([0xE3, 0x81, 0x82, 0x41], 1, cells);

        Assert.Equal([.. Character(0x3042, 3)[1..], Single('A')], cells);
    }

    [Fact]
    public void Decode_WithThreeBytesBefore_MatchesDecodingFromTheStart()
    {
        byte[] material =
        [
            0x41, 0xE3, 0x81, 0x82, 0xC3, 0xA9, 0xF0, 0x9F, 0x98, 0x80,
            0xE3, 0x81, 0x41, 0xE3, 0xC2, 0xA2, 0x80, 0xED, 0xA0, 0x80,
            0xE2, 0x80, 0x8B, 0x00, 0xC0, 0xAF, 0xE6, 0x97, 0xA5, 0xF4,
            0x90, 0x80, 0x80, 0x20, 0xE8, 0xAA, 0x9E, 0xC2, 0x85, 0xE3,
        ];
        var expected = DecodeAll(material);

        for (var s = 0; s < material.Length; s++)
        {
            for (var n = 1; n <= material.Length - s; n++)
            {
                var from = Math.Max(0, s - Utf8TextDecoder.Lookaround);
                var to = Math.Min(material.Length, s + n + Utf8TextDecoder.Lookaround);
                var cells = new TextCell[n];

                Utf8TextDecoder.Decode(material.AsSpan(from, to - from), s - from, cells);

                Assert.Equal(expected[s..(s + n)], cells);
            }
        }
    }
}
