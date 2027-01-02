using System;
using System.Text;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Models.Search;

public sealed record SearchMatchPreview(string HexBefore, string HexMatch, string HexAfter,
    string TextBefore, string TextMatch, string TextAfter)
{
    private const int BytesBeforeMatch = 4;
    private const int BytesFromMatch = 12;
    private const int HexByteWidth = 3;

    public static SearchMatchPreview Read(ByteBuffer buffer, long offset, int matchLength, TextColumnEncoding encoding)
    {
        var start = Math.Max(0, offset - BytesBeforeMatch);
        var end = Math.Min(buffer.Length, offset + BytesFromMatch);
        var matchStart = (int)(offset - start);
        var matchEnd = (int)(Math.Min(offset + matchLength, end) - start);

        var bytes = buffer.SliceToArray(start, (int)(end - start)).AsSpan();
        var hexBefore = HexText.Format(bytes[..matchStart]) + " ";
        var hexAfter = matchEnd < bytes.Length ? " " + HexText.Format(bytes[matchEnd..]) : "";
        var hexAfterLength = (BytesFromMatch - (matchEnd - matchStart)) * HexByteWidth;

        var cells = new TextCell[bytes.Length];
        TextColumnDecoder.Decode(buffer, encoding == TextColumnEncoding.Ascii ? TextColumnEncoding.Utf8 : encoding,
            start, cells, shiftUtf16: offset % 2 != 0);

        return new SearchMatchPreview(
            hexBefore.PadLeft(BytesBeforeMatch * HexByteWidth),
            HexText.Format(bytes[matchStart..matchEnd]),
            hexAfter.PadRight(hexAfterLength),
            FormatText(cells.AsSpan(..matchStart)),
            FormatText(cells.AsSpan(matchStart..matchEnd)),
            FormatText(cells.AsSpan(matchEnd..)));
    }

    private static string FormatText(ReadOnlySpan<TextCell> cells)
    {
        var text = new StringBuilder(cells.Length);
        foreach (var cell in cells)
        {
            if (cell.Kind == TextCellKind.Dot)
                text.Append('.');
            else if (cell.Kind != TextCellKind.Continuation)
                text.Append(char.ConvertFromUtf32(cell.CodePoint));
        }
        return text.ToString();
    }
}
