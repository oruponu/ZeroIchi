using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Text;

public sealed class ShiftJisTextDecoderTests
{
    private static readonly TextCell D = new(TextCellKind.Dot, 0, 1, 0);

    private static TextCell[] DecodeAll(params byte[] data)
    {
        var cells = new TextCell[data.Length];
        ShiftJisTextDecoder.Decode(data, 0, cells);
        return cells;
    }

    private static TextCell Single(char c) => new(TextCellKind.Single, c, 1, 0);

    private static TextCell[] Pair(char c) =>
        [new(TextCellKind.Lead, c, 2, 0), new(TextCellKind.Continuation, c, 2, 1)];

    [Fact]
    public void Decode_PrintableAscii_IsSingle()
    {
        Assert.Equal([Single('A'), Single(' '), Single('\\'), Single('~')], DecodeAll(0x41, 0x20, 0x5C, 0x7E));
    }

    [Fact]
    public void Decode_BytesWithoutACharacter_AreDots()
    {
        Assert.Equal([D, D, D, D, D, D, D, D], DecodeAll(0x00, 0x1F, 0x7F, 0x80, 0xA0, 0xFD, 0xFE, 0xFF));
    }

    [Fact]
    public void Decode_HalfWidthKatakana_IsSingle()
    {
        Assert.Equal([Single('\uFF61'), Single('ｱ'), Single('\uFF9F')], DecodeAll(0xA1, 0xB1, 0xDF));
    }

    [Theory]
    [InlineData(0x82, 0xA0, 'あ')]
    [InlineData(0x95, 0x5C, '表')]
    [InlineData(0x81, 0x40, '\u3000')]
    [InlineData(0x81, 0x45, '・')]
    [InlineData(0x87, 0x40, '①')]
    [InlineData(0xEE, 0xE0, '髙')]
    [InlineData(0xFB, 0xFC, '髙')]
    [InlineData(0xFA, 0x58, '㈱')]
    public void Decode_TwoByteCharacter(byte lead, byte trail, char expected)
    {
        Assert.Equal(Pair(expected), DecodeAll(lead, trail));
    }

    [Fact]
    public void Decode_InvalidTrail_RestartsAtTheFailingByte()
    {
        Assert.Equal([D, Single(' '), D, D, D, .. Pair('あ')], DecodeAll(0x81, 0x20, 0x82, 0xFD, 0x7F, 0x82, 0xA0));
    }

    [Fact]
    public void Decode_TruncatedAtTheEnd_IsDot()
    {
        Assert.Equal([Single('A'), D], DecodeAll(0x41, 0x82));
    }

    [Fact]
    public void Decode_UnassignedPairWithAnAsciiTrail_KeepsTheAsciiByte()
    {
        Assert.Equal([D, Single('A'), Single('B')], DecodeAll(0x85, 0x41, 0x42));
    }

    [Fact]
    public void Decode_UnassignedPair_IsDots()
    {
        Assert.Equal([D, D, Single('A')], DecodeAll(0x85, 0x9F, 0x41));
    }

    [Fact]
    public void Decode_UserDefinedCharacter_IsDots()
    {
        Assert.Equal([D, D, Single('A')], DecodeAll(0xF0, 0x40, 0x41));
    }

    [Fact]
    public void Decode_StartingInsideACharacter_MarksTheRestAsContinuation()
    {
        var cells = new TextCell[2];

        ShiftJisTextDecoder.Decode([0x95, 0x5C, 0x41], 1, cells);

        Assert.Equal([Pair('表')[1], Single('A')], cells);
    }

    [Theory]
    [InlineData(new byte[0], 0)]
    [InlineData(new byte[] { 0x41, 0x82 }, 1)]
    [InlineData(new byte[] { 0x82, 0xA0 }, 0)]
    [InlineData(new byte[] { 0x82, 0x9F }, 2)]
    [InlineData(new byte[] { 0x80, 0x81, 0xE0, 0xFC }, 3)]
    [InlineData(new byte[] { 0x82, 0xFD }, 0)]
    public void CountTrailingLeadBytes(byte[] data, int expected)
    {
        Assert.Equal(expected, ShiftJisTextDecoder.CountTrailingLeadBytes(data));
    }
}
