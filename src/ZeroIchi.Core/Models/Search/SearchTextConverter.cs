using System;
using System.Linq;
using System.Text;
using ZeroIchi.Models.Buffers;
using ZeroIchi.Models.Text;

namespace ZeroIchi.Models.Search;

// TextColumnEncoding.Ascii is searched as UTF-8
public static class SearchTextConverter
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly Encoding Utf16Le = new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
    private static readonly Encoding Utf16Be = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);

    // Returns null when the encoding lacks a character of the text
    public static byte[]? ToBytes(string text, TextColumnEncoding encoding)
    {
        if (encoding == TextColumnEncoding.ShiftJis)
            text = string.Concat(text.Select(ToCodePage932));

        try
        {
            return EncodingOf(encoding).GetBytes(text);
        }
        catch (EncoderFallbackException)
        {
            return null;
        }
    }

    public static string ToHex(string text, TextColumnEncoding encoding) =>
        ToBytes(text, encoding) is { } bytes ? HexText.Format(bytes) : text;

    // Returns the input unchanged unless it is spaced hex pairs of visible text that encodes back to the same bytes
    public static string ToText(string hexText, TextColumnEncoding encoding)
    {
        var pairs = hexText.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (pairs.Length < 2 || !pairs.All(pair => pair.Length == 2 && pair.All(char.IsAsciiHexDigit)))
            return hexText;

        var bytes = Convert.FromHexString(string.Concat(pairs));
        var cells = new TextCell[bytes.Length];
        TextColumnDecoder.Decode(new ArrayByteBuffer(bytes),
            encoding == TextColumnEncoding.Ascii ? TextColumnEncoding.Utf8 : encoding, 0, cells);
        if (cells.Any(cell => cell.Kind == TextCellKind.Dot)) return hexText;

        var text = EncodingOf(encoding).GetString(bytes);
        // Some code page 932 characters have more than one byte sequence, and a search would only find one of them
        var findsTheSameBytes = ToBytes(text, encoding) is { } found && found.AsSpan().SequenceEqual(bytes);
        return string.IsNullOrWhiteSpace(text) || !findsTheSameBytes ? hexText : text;
    }

    private static Encoding EncodingOf(TextColumnEncoding encoding) => encoding switch
    {
        TextColumnEncoding.ShiftJis => ShiftJisEncoding.Instance,
        TextColumnEncoding.Utf16Le => Utf16Le,
        TextColumnEncoding.Utf16Be => Utf16Be,
        _ => Utf8,
    };

    // Shift_JIS has these symbols, but code page 932 maps their bytes to other characters. macOS types the former
    private static char ToCodePage932(char c) => c switch
    {
        '\u2014' => '\u2015',
        '\u2016' => '\u2225',
        '\u2212' => '\uFF0D',
        '\u301C' => '\uFF5E',
        '\u00A2' => '\uFFE0',
        '\u00A3' => '\uFFE1',
        '\u00AC' => '\uFFE2',
        '\u00A5' => '\\',
        '\u203E' => '~',
        _ => c,
    };
}
