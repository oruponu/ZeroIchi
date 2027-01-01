using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Text;

public sealed class TextColumnDecoderTests
{
    private static TextCell[] Decode(byte[] data, TextColumnEncoding encoding, long offset, int count)
    {
        var cells = new TextCell[count];
        TextColumnDecoder.Decode(new ArrayByteBuffer(data), encoding, offset, cells);
        return cells;
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8)]
    [InlineData(TextColumnEncoding.ShiftJis)]
    [InlineData(TextColumnEncoding.Utf16Le)]
    [InlineData(TextColumnEncoding.Utf16Be)]
    public void Decode_AnyRange_MatchesDecodingTheWholeFile(TextColumnEncoding encoding)
    {
        byte[] data =
        [
            0x41, 0xE3, 0x81, 0x82, 0xC3, 0xA9, 0xF0, 0x9F, 0x98, 0x80, 0x95, 0x5C, 0x95, 0x5C, 0x85, 0x41,
            0x3D, 0xD8, 0xFC, 0xDD, 0xD8, 0x3D, 0xDD, 0xFC, 0x3D, 0xD8, 0x3D, 0xD8, 0xFC, 0xDD, 0xB1, 0x82,
            0xE5, 0xE5, 0xE5, 0xE5, 0xE5, 0x83, 0x5C, 0x00, 0x81, 0x20, 0xF0, 0x40, 0x85, 0x9F, 0x9F, 0x82, 0xA0,
        ];
        var expected = Decode(data, encoding, 0, data.Length);
        Assert.Contains(expected, cell => cell.Kind == TextCellKind.Lead);

        for (var start = 0; start < data.Length; start++)
        {
            for (var count = 1; count <= data.Length - start; count++)
                Assert.Equal(expected[start..(start + count)], Decode(data, encoding, start, count));
        }
    }

    [Theory]
    [InlineData(1_000)]
    [InlineData(20_000)]
    public void Decode_ShiftJis_FarInsideARunOfLeadBytes_KeepsTheBoundaries(int length)
    {
        byte[] data = [0x00, .. Enumerable.Repeat((byte)0xE5, length)];

        var cells = Decode(data, TextColumnEncoding.ShiftJis, length - 10, 2);

        Assert.Equal([new(TextCellKind.Continuation, '裹', 2, 1), new(TextCellKind.Lead, '裹', 2, 0)], cells);
    }

    [Theory]
    [InlineData(150_000)]
    [InlineData(150_001)]
    public void Decode_ShiftJis_RunLongerThanTheLookback_StartsCharactersAtEvenOffsets(int offset)
    {
        byte[] data = [0x00, .. Enumerable.Repeat((byte)0xE5, 200_000)];

        var cell = Decode(data, TextColumnEncoding.ShiftJis, offset, 1)[0];

        Assert.Equal(offset % 2 == 0 ? TextCellKind.Lead : TextCellKind.Continuation, cell.Kind);
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8)]
    [InlineData(TextColumnEncoding.ShiftJis)]
    [InlineData(TextColumnEncoding.Utf16Le)]
    [InlineData(TextColumnEncoding.Utf16Be)]
    public void Decode_NoCells_DoesNotRead(TextColumnEncoding encoding)
    {
        Assert.Empty(Decode([], encoding, 0, 0));
    }
}
