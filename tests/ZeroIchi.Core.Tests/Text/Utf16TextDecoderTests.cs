using System.Buffers.Binary;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Text;

public sealed class Utf16TextDecoderTests
{
    private const int Tower = 0x1F5FC;

    private static readonly TextCell D = new(TextCellKind.Dot, 0, 1, 0);

    private static byte[] Bytes(bool bigEndian, params ushort[] units)
    {
        var data = new byte[units.Length * 2];
        for (var i = 0; i < units.Length; i++)
        {
            if (bigEndian)
                BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(i * 2), units[i]);
            else
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(i * 2), units[i]);
        }
        return data;
    }

    private static TextCell[] Decode(bool bigEndian, byte[] data, int start = 0)
    {
        var cells = new TextCell[data.Length - start];
        Utf16TextDecoder.Decode(data, bigEndian, start, cells);
        return cells;
    }

    private static TextCell[] Character(int codePoint, int length = 2)
    {
        var cells = new TextCell[length];
        for (var i = 0; i < length; i++)
        {
            cells[i] = new TextCell(i == 0 ? TextCellKind.Lead : TextCellKind.Continuation,
                codePoint, (byte)length, (byte)i);
        }
        return cells;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Decode_Characters(bool bigEndian)
    {
        var data = Bytes(bigEndian, 'A', 'あ', 0xD83D, 0xDDFC);

        Assert.Equal([.. Character('A'), .. Character('あ'), .. Character(Tower, 4)], Decode(bigEndian, data));
    }

    [Fact]
    public void Decode_ByteOrder_ReadsTheOtherCharacter()
    {
        Assert.Equal(Character(0x4100), Decode(bigEndian: true, [0x41, 0x00]));
    }

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x000A)]
    [InlineData(0x0085)]
    [InlineData(0x200B)]
    [InlineData(0xE000)]
    [InlineData(0xFEFF)]
    [InlineData(0xFFFF)]
    [InlineData(0xD83D)]
    [InlineData(0xDDFC)]
    public void Decode_UnitsWithoutAVisibleCharacter_AreDots(int unit)
    {
        Assert.Equal([D, D, .. Character('A')], Decode(false, Bytes(false, (ushort)unit, 'A')));
    }

    [Fact]
    public void Decode_HighSurrogateTwice_PairsTheSecondOne()
    {
        Assert.Equal([D, D, .. Character(Tower, 4)], Decode(false, Bytes(false, 0xD83D, 0xD83D, 0xDDFC)));
    }

    [Fact]
    public void Decode_TruncatedAtTheEnd_IsDots()
    {
        Assert.Equal([.. Character('A'), D], Decode(false, [0x41, 0x00, 0x42]));
        Assert.Equal([D, D, D], Decode(false, [0x3D, 0xD8, 0xFC]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Decode_StartingInsideACharacter_MarksTheRestAsContinuation(int start)
    {
        Assert.Equal(Character(Tower, 4)[start..], Decode(false, Bytes(false, 0xD83D, 0xDDFC), start));
    }
}
