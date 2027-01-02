using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Tests.Text;

public sealed class TextColumnDecoderTests
{
    private static readonly TextCell Dot = new(TextCellKind.Dot, 0, 1, 0);

    private static TextCell[] Decode(byte[] data, TextColumnEncoding encoding, long offset, int count,
        bool shiftUtf16 = false)
    {
        var cells = new TextCell[count];
        TextColumnDecoder.Decode(new ArrayByteBuffer(data), encoding, offset, cells, shiftUtf16);
        return cells;
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8, false)]
    [InlineData(TextColumnEncoding.ShiftJis, false)]
    [InlineData(TextColumnEncoding.Utf16Le, false)]
    [InlineData(TextColumnEncoding.Utf16Be, false)]
    [InlineData(TextColumnEncoding.Utf16Le, true)]
    [InlineData(TextColumnEncoding.Utf16Be, true)]
    public void Decode_AnyRange_MatchesDecodingTheWholeFile(TextColumnEncoding encoding, bool shiftUtf16)
    {
        byte[] data =
        [
            0x41, 0xE3, 0x81, 0x82, 0xC3, 0xA9, 0xF0, 0x9F, 0x98, 0x80, 0x95, 0x5C, 0x95, 0x5C, 0x85, 0x41,
            0x3D, 0xD8, 0xFC, 0xDD, 0xD8, 0x3D, 0xDD, 0xFC, 0x3D, 0xD8, 0x3D, 0xD8, 0xFC, 0xDD, 0xB1, 0x82,
            0xE5, 0xE5, 0xE5, 0xE5, 0xE5, 0x83, 0x5C, 0x00, 0x81, 0x20, 0xF0, 0x40, 0x85, 0x9F, 0x9F, 0x82, 0xA0,
            0x3D, 0xD8, 0xFC, 0xDD, 0xD8, 0x3D, 0xDD, 0xFC,
        ];
        var expected = Decode(data, encoding, 0, data.Length, shiftUtf16);
        Assert.Contains(expected, cell => cell.Kind == TextCellKind.Lead);
        if (encoding is TextColumnEncoding.Utf16Le or TextColumnEncoding.Utf16Be)
            Assert.Contains(expected, cell => cell.Length == 4);

        for (var start = 0; start < data.Length; start++)
        {
            for (var count = 1; count <= data.Length - start; count++)
                Assert.Equal(expected[start..(start + count)], Decode(data, encoding, start, count, shiftUtf16));
        }
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf16Le, new byte[] { 0xFF, 0x71, 0x67, 0xAC, 0x4E })]
    [InlineData(TextColumnEncoding.Utf16Be, new byte[] { 0xFF, 0x67, 0x71, 0x4E, 0xAC })]
    public void Decode_ShiftedUtf16_ReadsTextStartingAtAnOddOffset(TextColumnEncoding encoding, byte[] data)
    {
        Assert.Equal(
            [
                Dot, new(TextCellKind.Lead, '東', 2, 0), new(TextCellKind.Continuation, '東', 2, 1),
                new(TextCellKind.Lead, '京', 2, 0), new(TextCellKind.Continuation, '京', 2, 1),
            ],
            Decode(data, encoding, 0, data.Length, shiftUtf16: true));
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf16Le)]
    [InlineData(TextColumnEncoding.Utf16Be)]
    public void Decode_ShiftedUtf16_ReadsTheBytesAfterTheFirstLikeAFile(TextColumnEncoding encoding)
    {
        byte[] data = [0x41, 0x3D, 0xD8, 0xFC, 0xDD, 0xD8, 0x3D, 0xDD, 0xFC, 0x3D, 0xD8, 0x42, 0x00, 0x00, 0x43, 0x44];

        for (var length = 1; length <= data.Length; length++)
        {
            Assert.Equal([Dot, .. Decode(data[1..length], encoding, 0, length - 1)],
                Decode(data[..length], encoding, 0, length, shiftUtf16: true));
        }
    }

    [Theory]
    [InlineData(TextColumnEncoding.Utf8)]
    [InlineData(TextColumnEncoding.ShiftJis)]
    public void Decode_ShiftedUtf16_DoesNotChangeOtherEncodings(TextColumnEncoding encoding)
    {
        byte[] data = [0xE3, 0x81, 0x82, 0x95, 0x5C, 0x41];

        Assert.Equal(Decode(data, encoding, 0, data.Length), Decode(data, encoding, 0, data.Length, shiftUtf16: true));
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
    [InlineData(TextColumnEncoding.Utf8, false)]
    [InlineData(TextColumnEncoding.ShiftJis, false)]
    [InlineData(TextColumnEncoding.Utf16Le, false)]
    [InlineData(TextColumnEncoding.Utf16Be, false)]
    [InlineData(TextColumnEncoding.Utf16Le, true)]
    [InlineData(TextColumnEncoding.Utf16Be, true)]
    public void Decode_NoCells_DoesNotRead(TextColumnEncoding encoding, bool shiftUtf16)
    {
        Assert.Empty(Decode([], encoding, 0, 0, shiftUtf16));
    }
}
